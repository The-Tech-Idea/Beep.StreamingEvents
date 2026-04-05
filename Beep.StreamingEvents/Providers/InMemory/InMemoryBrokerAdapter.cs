using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Engine;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Fully in-memory <see cref="IBrokerAdapter"/> implementation for local development and unit tests.
    /// <para>
    /// Supports multi-topic, multi-subscriber pub-sub with subscription type awareness:
    /// ConsumerGroup (fan-out), Exclusive, Shared (round-robin), Failover, and KeyShared.
    /// </para>
    /// Thread-safe. Call <see cref="Reset"/> between tests to clear all state.
    /// </summary>
    public sealed class InMemoryBrokerAdapter : IBrokerAdapter, IDisposable
    {
        private readonly int _channelCapacity;
        private bool _connected;
        private bool _disposed;

        // Per topic → list of subscriber entries with metadata
        private readonly ConcurrentDictionary<string, SubscriberGroup> _subscriberGroups =
            new(StringComparer.OrdinalIgnoreCase);

        // Topic registry (mirrors EnsureTopicAsync calls for TopicExistsAsync checks)
        private readonly ConcurrentDictionary<string, TopicDescriptor> _topicRegistry =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Fired whenever a message is published — useful for test spy assertions.</summary>
        public event EventHandler<BrokerMessage>? MessagePublished;

        public string BrokerType => "InMemory";

        public InMemoryBrokerAdapter(int channelCapacity = 10_000)
        {
            _channelCapacity = channelCapacity;
        }

        // ── Lifecycle ────────────────────────────────────────────────────────────

        public Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            _connected = true;
            return Task.CompletedTask;
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            _connected = false;
            return Task.CompletedTask;
        }

        // ── Topic Management ─────────────────────────────────────────────────────

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default) =>
            Task.FromResult(_topicRegistry.ContainsKey(topic));

        public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default)
        {
            _topicRegistry.TryAdd(descriptor.ResolvedTopicName, descriptor);
            _subscriberGroups.GetOrAdd(descriptor.ResolvedTopicName, _ => new SubscriberGroup());
            return Task.CompletedTask;
        }

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            _topicRegistry.TryRemove(topic, out _);
            if (_subscriberGroups.TryRemove(topic, out var group))
                group.CompleteAll();
            return Task.CompletedTask;
        }

        // ── Publish ──────────────────────────────────────────────────────────────

        public async Task<PublishResult> PublishAsync(BrokerPublishRequest request, CancellationToken cancellationToken = default)
        {
            var msg = BuildMessage(request);
            var group = _subscriberGroups.GetOrAdd(request.Topic, _ => new SubscriberGroup());

            await group.DispatchAsync(msg, cancellationToken).ConfigureAwait(false);

            MessagePublished?.Invoke(this, msg);
            return PublishResult.Ok(request.EventId ?? Guid.NewGuid().ToString("N"));
        }

        public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync(
            IEnumerable<BrokerPublishRequest> requests,
            CancellationToken cancellationToken = default)
        {
            var results = new List<PublishResult>();
            foreach (var req in requests)
                results.Add(await PublishAsync(req, cancellationToken).ConfigureAwait(false));
            return results;
        }

        // ── Subscribe ────────────────────────────────────────────────────────────

        /// <summary>
        /// Returns an <see cref="IAsyncEnumerable{BrokerMessage}"/> that receives messages
        /// published to <paramref name="request"/>.<see cref="BrokerSubscribeRequest.Topic"/>.
        /// Honors <see cref="BrokerSubscribeRequest.SubscriptionType"/> for routing behavior:
        /// ConsumerGroup (fan-out), Exclusive, Shared (round-robin), Failover, KeyShared.
        /// </summary>
        public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(
            BrokerSubscribeRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var group = _subscriberGroups.GetOrAdd(request.Topic, _ => new SubscriberGroup());
            var subName = request.SubscriptionName ?? request.ConsumerGroupId ?? Guid.NewGuid().ToString("N");

            var entry = new SubscriberEntry(
                Channel.CreateBounded<BrokerMessage>(new BoundedChannelOptions(_channelCapacity)
                {
                    FullMode = BoundedChannelFullMode.Wait,
                    SingleWriter = false,
                    SingleReader = true,
                    AllowSynchronousContinuations = false
                }),
                request.SubscriptionType,
                subName,
                request.KeySharedBuckets);

            if (!group.TryAdd(entry))
            {
                // Exclusive subscription already held — fail
                yield break;
            }

            using var reg = cancellationToken.Register(() => entry.Channel.Writer.TryComplete());

            try
            {
                await foreach (var msg in entry.Channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                    yield return msg;
            }
            finally
            {
                entry.Channel.Writer.TryComplete();
                group.Remove(entry);
            }
        }

        // ── Ack / Nack ───────────────────────────────────────────────────────────

        public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;   // in-memory: consume-on-read; no explicit offset commit needed

        public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        // ── Test Helpers ─────────────────────────────────────────────────────────

        /// <summary>Injects a pre-built message onto a topic — useful for seeding test data.</summary>
        public async Task InjectAsync(string topic, BrokerMessage message, CancellationToken cancellationToken = default)
        {
            var group = _subscriberGroups.GetOrAdd(topic, _ => new SubscriberGroup());
            await group.DispatchAsync(message, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Creates a minimal <see cref="BrokerMessage"/> for a given topic and payload.</summary>
        public static BrokerMessage BuildTestMessage(string topic, byte[] payloadBytes, string? eventId = null) =>
            new BrokerMessage
            {
                Topic        = topic,
                EventId      = eventId ?? Guid.NewGuid().ToString("N"),
                PayloadBytes = payloadBytes,
                Partition    = 0,
                Offset       = 0,
                ContentType  = "application/json",
                Headers      = new Dictionary<string, string>(StringComparer.Ordinal),
                AckHandle    = new object()
            };

        /// <summary>Signals end-of-stream for a topic; all active subscriptions will complete.</summary>
        public void CompleteTopicFeed(string topic)
        {
            if (_subscriberGroups.TryGetValue(topic, out var group))
                group.CompleteAll();
        }

        /// <summary>Returns the number of active subscriptions on a topic.</summary>
        public int SubscriberCount(string topic) =>
            _subscriberGroups.TryGetValue(topic, out var group) ? group.Count : 0;

        /// <summary>Removes all topics and subscriptions. Call between unit tests.</summary>
        public void Reset()
        {
            foreach (var kv in _subscriberGroups) kv.Value.CompleteAll();
            _subscriberGroups.Clear();
            _topicRegistry.Clear();
        }

        // ── Internal ─────────────────────────────────────────────────────────────

        private static BrokerMessage BuildMessage(BrokerPublishRequest req) => new BrokerMessage
        {
            Topic        = req.Topic,
            EventId      = req.EventId ?? Guid.NewGuid().ToString("N"),
            PayloadBytes = req.PayloadBytes,
            ContentType  = req.ContentType,
            Headers      = req.Headers ?? new Dictionary<string, string>(StringComparer.Ordinal),
            Partition    = 0,
            Offset       = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            AckHandle    = new object()
        };

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Reset();
        }

        // ── Subscriber tracking ──────────────────────────────────────────────────

        private sealed record SubscriberEntry(
            Channel<BrokerMessage> Channel,
            SubscriptionType Type,
            string SubscriptionName,
            int KeySharedBuckets);

        /// <summary>
        /// Tracks all subscribers for a single topic, grouping by subscription name.
        /// Handles routing logic based on subscription type.
        /// </summary>
        private sealed class SubscriberGroup
        {
            private readonly object _lock = new();
            private readonly List<SubscriberEntry> _entries = new();
            private readonly Dictionary<string, int> _roundRobinCounters = new(StringComparer.Ordinal);

            public int Count
            {
                get { lock (_lock) return _entries.Count; }
            }

            /// <summary>
            /// Tries to add a subscriber. Returns false if an Exclusive subscription is already held.
            /// </summary>
            public bool TryAdd(SubscriberEntry entry)
            {
                lock (_lock)
                {
                    if (entry.Type == SubscriptionType.Exclusive)
                    {
                        // Reject if another subscriber already holds this exclusive subscription
                        bool held = _entries.Any(e =>
                            e.Type == SubscriptionType.Exclusive &&
                            e.SubscriptionName == entry.SubscriptionName);
                        if (held) return false;
                    }

                    _entries.Add(entry);
                    return true;
                }
            }

            public void Remove(SubscriberEntry entry)
            {
                lock (_lock)
                    _entries.Remove(entry);
            }

            public void CompleteAll()
            {
                lock (_lock)
                {
                    foreach (var e in _entries)
                        e.Channel.Writer.TryComplete();
                    _entries.Clear();
                    _roundRobinCounters.Clear();
                }
            }

            /// <summary>
            /// Dispatches a message to the appropriate subscribers based on subscription type.
            /// </summary>
            public async Task DispatchAsync(BrokerMessage msg, CancellationToken ct)
            {
                List<SubscriberEntry> snapshot;
                lock (_lock)
                    snapshot = _entries.ToList();

                if (snapshot.Count == 0) return;

                // Group entries by subscription name for targeted routing
                var groups = snapshot.GroupBy(e => (e.Type, e.SubscriptionName));

                foreach (var grp in groups)
                {
                    var entries = grp.ToList();
                    var type = grp.Key.Type;

                    long sequence = 0;
                    if (type == SubscriptionType.Shared)
                    {
                        var subName = grp.Key.SubscriptionName ?? string.Empty;
                        int idx;
                        lock (_lock)
                        {
                            _roundRobinCounters.TryGetValue(subName, out idx);
                            _roundRobinCounters[subName] = idx + 1;
                        }
                        sequence = idx;
                    }

                    string? messageKey = null;
                    msg.Headers?.TryGetValue("beep-key", out messageKey);

                    var decision = SubscriptionRoutingRules.GetDispatchDecision(
                        type,
                        entries.Count,
                        sequence,
                        messageKey,
                        entries.Count > 0 ? entries[0].KeySharedBuckets : 256);

                    if (decision.IsBroadcast)
                    {
                        foreach (var e in entries)
                            await WriteAsync(e.Channel, msg, ct).ConfigureAwait(false);
                        continue;
                    }

                    await WriteAsync(entries[decision.TargetIndex].Channel, msg, ct).ConfigureAwait(false);
                }
            }

            private static async Task WriteAsync(Channel<BrokerMessage> ch, BrokerMessage msg, CancellationToken ct)
            {
                if (!ch.Writer.TryWrite(msg))
                    await ch.Writer.WriteAsync(msg, ct).ConfigureAwait(false);
            }
        }
    }
}
