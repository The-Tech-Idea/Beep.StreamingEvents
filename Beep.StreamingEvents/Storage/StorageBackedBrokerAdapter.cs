using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Engine;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// An <see cref="IBrokerAdapter"/> backed by an <see cref="IStreamStorageProvider"/>.
    /// Publish persists to storage, then fans messages to in-process subscribers.
    /// Subscribe starts a polling loop that reads from committed offset and also
    /// receives real-time notifications for new messages.
    /// Honors <see cref="BrokerSubscribeRequest.SubscriptionType"/> for routing behavior.
    /// </summary>
    public sealed class StorageBackedBrokerAdapter : IBrokerAdapter
    {
        private readonly IStreamStorageProvider _storage;
        private readonly IConsumerOffsetStore _offsetStore;
        private readonly ConcurrentDictionary<string, TopicDescriptor> _topics = new(StringComparer.OrdinalIgnoreCase);

        // topic → list of notification channels (one per subscriber)
        private readonly ConcurrentDictionary<string, ConcurrentBag<Channel<long>>> _notifications = new(StringComparer.OrdinalIgnoreCase);

        // Subscription-type-aware routing state per topic::subscriptionName
        private readonly ConcurrentDictionary<string, SubscriptionState> _subscriptionStates = new(StringComparer.OrdinalIgnoreCase);

        private volatile bool _disposed;

        public StorageBackedBrokerAdapter(IStreamStorageProvider storage, IConsumerOffsetStore offsetStore = null)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            _offsetStore = offsetStore;
        }

        public IStreamStorageProvider StorageProvider => _storage;

        // ── IBrokerAdapter.BrokerType ─────────────────────────────────────────

        public string BrokerType => "StorageBacked";

        // ── Lifecycle ─────────────────────────────────────────────────────────

        /// <summary>
        /// Initialises the storage provider, then hydrates <see cref="_topics"/> from whatever
        /// is already persisted so that topics created in a previous run are immediately available
        /// for publish/subscribe after a node restart — without requiring an explicit
        /// <see cref="EnsureTopicAsync"/> call.
        /// </summary>
        public async Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            // Let the storage provider discover / recover persisted data from disk (no-op for in-memory).
            await _storage.InitializeAsync(cancellationToken).ConfigureAwait(false);

            var persisted = await _storage.ListTopicsAsync(cancellationToken).ConfigureAwait(false);
            foreach (var name in persisted)
            {
                if (!_topics.ContainsKey(name))
                {
                    var meta = await _storage.GetTopicMetadataAsync(name, cancellationToken).ConfigureAwait(false);
                    _topics[name] = new TopicDescriptor
                    {
                        TopicName      = name,
                        PartitionCount = meta?.PartitionCount ?? 1,
                    };
                }
            }
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        // ── Topic management ──────────────────────────────────────────────────

        public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default)
        {
            _topics[descriptor.TopicName] = descriptor;
            return _storage.CreateTopicAsync(descriptor.TopicName, descriptor.PartitionCount, TopicStorageConfig.Default, cancellationToken);
        }

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            _topics.TryRemove(topic, out _);
            _notifications.TryRemove(topic, out _);
            return _storage.DeleteTopicAsync(topic, cancellationToken);
        }

        public async Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (_topics.ContainsKey(topic)) return true;
            return await _storage.TopicExistsAsync(topic, cancellationToken);
        }

        public async Task<IReadOnlyList<TopicDescriptor>> ListTopicsAsync(CancellationToken cancellationToken = default)
        {
            var stored = await _storage.ListTopicsAsync(cancellationToken);
            var result = new List<TopicDescriptor>();
            foreach (var name in stored)
            {
                if (_topics.TryGetValue(name, out var desc))
                {
                    result.Add(desc);
                }
                else
                {
                    var meta = await _storage.GetTopicMetadataAsync(name, cancellationToken);
                    if (meta != null)
                    {
                        var d = new TopicDescriptor { TopicName = name, PartitionCount = meta.PartitionCount };
                        _topics[name] = d;
                        result.Add(d);
                    }
                }
            }
            return result;
        }

        // ── Publish ───────────────────────────────────────────────────────────

        public async Task<PublishResult> PublishAsync(BrokerPublishRequest request, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (!_topics.TryGetValue(request.Topic, out var desc))
            {
                // Lazy-load: topic may have been created via admin after startup.
                var meta = await _storage.GetTopicMetadataAsync(request.Topic, cancellationToken).ConfigureAwait(false);
                if (meta is null)
                    return PublishResult.Fail(request.EventId, $"Topic '{request.Topic}' not found.");
                desc = new TopicDescriptor { TopicName = request.Topic, PartitionCount = meta.PartitionCount };
                _topics[request.Topic] = desc;
            }

            // Determine partition
            int partition = ResolvePartition(request.PartitionKey, desc.PartitionCount);

            var stored = new StoredMessage
            {
                Key = request.PartitionKey,
                Value = request.PayloadBytes,
                Headers = request.Headers,
                Timestamp = DateTime.UtcNow,
                EventType = request.ContentType,
                EventId = request.EventId
            };

            long offset = await _storage.AppendAsync(request.Topic, partition, stored, cancellationToken);

            // Notify subscribers
            NotifySubscribers(request.Topic, offset);

            return PublishResult.Ok(request.EventId);
        }

        public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync(
            IEnumerable<BrokerPublishRequest> requests,
            CancellationToken cancellationToken = default)
        {
            var results = new List<PublishResult>();
            foreach (var request in requests)
            {
                results.Add(await PublishAsync(request, cancellationToken));
            }
            return results;
        }

        // ── Subscribe ─────────────────────────────────────────────────────────

        public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(
            BrokerSubscribeRequest request,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (!_topics.TryGetValue(request.Topic, out var desc))
            {
                // Lazy-load: topic may have been created via admin after startup.
                var meta = await _storage.GetTopicMetadataAsync(request.Topic, cancellationToken).ConfigureAwait(false);
                if (meta is null)
                    throw new InvalidOperationException($"Topic '{request.Topic}' not found.");
                desc = new TopicDescriptor { TopicName = request.Topic, PartitionCount = meta.PartitionCount };
                _topics[request.Topic] = desc;
            }

            var subName = request.SubscriptionName ?? request.ConsumerGroupId ?? Guid.NewGuid().ToString("N");
            var subscriberId = request.ConsumerGroupId ?? Guid.NewGuid().ToString("N");
            var subKey = $"{request.Topic}::{subName}";
            var state = _subscriptionStates.GetOrAdd(subKey, _ =>
                new SubscriptionState(request.SubscriptionType, request.KeySharedBuckets));

            int regIndex = state.TryRegister(subscriberId);
            if (regIndex < 0)
            {
                // Exclusive subscription already held by another subscriber
                yield break;
            }

            // Determine which partitions to consume (all)
            int partitionCount = desc.PartitionCount;

            // Get committed offset per partition
            var offsets = new long[partitionCount];
            for (int p = 0; p < partitionCount; p++)
            {
                long committed = await _storage.GetCommittedOffsetAsync(
                    request.ConsumerGroupId ?? "default", request.Topic, p, cancellationToken);
                offsets[p] = committed + 1; // start after committed
            }

            // Create a notification channel for this subscriber
            var notifChannel = Channel.CreateUnbounded<long>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });
            var bag = _notifications.GetOrAdd(request.Topic, _ => new ConcurrentBag<Channel<long>>());
            bag.Add(notifChannel);

            try
            {
                while (!cancellationToken.IsCancellationRequested && !_disposed)
                {
                    bool anyMessages = false;

                    for (int p = 0; p < partitionCount; p++)
                    {
                        var messages = await _storage.ReadAsync(request.Topic, p, offsets[p], 100, cancellationToken);
                        foreach (var msg in messages)
                        {
                            offsets[p] = msg.Offset + 1;

                            // Apply subscription-type routing
                            if (!state.ShouldYield(subscriberId, msg))
                                continue;

                            yield return BuildMessage(request.Topic, p, msg);
                            anyMessages = true;

                            if (request.AutoCommit)
                            {
                                await _storage.CommitOffsetAsync(
                                    request.ConsumerGroupId ?? "default", request.Topic, p, msg.Offset, cancellationToken).ConfigureAwait(false);
                            }
                        }
                    }

                    if (!anyMessages)
                    {
                        // Wait for notification of new messages or timeout
                        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        cts.CancelAfter(TimeSpan.FromMilliseconds(500));
                        try
                        {
                            await notifChannel.Reader.ReadAsync(cts.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                        {
                            // Timeout — just loop again
                        }
                    }
                }
            }
            finally
            {
                notifChannel.Writer.TryComplete();
                state.Unregister(subscriberId);
            }
        }

        // ── Acknowledge ───────────────────────────────────────────────────────

        public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default)
        {
            var consumerGroup = request.AckHandle as string ?? "default";
            if (_offsetStore is not null)
                return _offsetStore.CommitOffsetAsync(consumerGroup, request.Topic, request.Partition, request.Offset, cancellationToken);
            return _storage.CommitOffsetAsync(consumerGroup, request.Topic, request.Partition, request.Offset, cancellationToken);
        }

        public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default)
        {
            // Nack is a no-op for storage-backed adapter — message will be re-read on next poll
            // since offset was not committed.
            return Task.CompletedTask;
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            foreach (var bag in _notifications.Values)
                foreach (var ch in bag)
                    ch.Writer.TryComplete();

            _notifications.Clear();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static int ResolvePartition(string partitionKey, int partitionCount)
        {
            if (partitionCount <= 1) return 0;
            if (string.IsNullOrEmpty(partitionKey)) return 0;
            return Math.Abs(partitionKey.GetHashCode()) % partitionCount;
        }

        private void NotifySubscribers(string topic, long offset)
        {
            if (!_notifications.TryGetValue(topic, out var bag)) return;
            foreach (var ch in bag)
                ch.Writer.TryWrite(offset);
        }

        private static BrokerMessage BuildMessage(string topic, int partition, StoredMessage stored)
        {
            return new BrokerMessage
            {
                Topic = topic,
                Partition = partition,
                Offset = stored.Offset,
                EventId = stored.EventId,
                PayloadBytes = stored.Value,
                ContentType = stored.EventType,
                Headers = stored.Headers,
                AckHandle = null
            };
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(StorageBackedBrokerAdapter));
        }

        // ── Subscription-type routing state ───────────────────────────────────

        /// <summary>
        /// Tracks registered subscribers per subscription and applies routing logic
        /// based on <see cref="SubscriptionType"/>.
        /// </summary>
        private sealed class SubscriptionState
        {
            private readonly object _lock = new();
            private readonly List<string> _subscribers = new();
            private string? _exclusiveHolder;

            public SubscriptionType Type { get; }
            public int KeySharedBuckets { get; }

            public SubscriptionState(SubscriptionType type, int keySharedBuckets)
            {
                Type = type;
                KeySharedBuckets = keySharedBuckets;
            }

            /// <summary>
            /// Registers a subscriber. Returns the subscriber's index (>= 0) or -1 if rejected
            /// (e.g. exclusive subscription already held).
            /// </summary>
            public int TryRegister(string subscriberId)
            {
                lock (_lock)
                {
                    if (Type == SubscriptionType.Exclusive)
                    {
                        if (!SubscriptionRoutingRules.CanAcquireExclusive(_exclusiveHolder, subscriberId))
                            return -1;
                        _exclusiveHolder = subscriberId;
                    }

                    var idx = _subscribers.IndexOf(subscriberId);
                    if (idx < 0)
                    {
                        _subscribers.Add(subscriberId);
                        idx = _subscribers.Count - 1;
                    }
                    return idx;
                }
            }

            public void Unregister(string subscriberId)
            {
                lock (_lock)
                {
                    _subscribers.Remove(subscriberId);
                    if (_exclusiveHolder == subscriberId)
                        _exclusiveHolder = null;
                }
            }

            /// <summary>
            /// Determines whether the given subscriber should yield this message
            /// based on the subscription type routing rules.
            /// </summary>
            public bool ShouldYield(string subscriberId, StoredMessage msg)
            {
                lock (_lock)
                {
                    var subscriberIndex = _subscribers.IndexOf(subscriberId);
                    if (subscriberIndex < 0)
                        return false;

                    var decision = SubscriptionRoutingRules.GetDispatchDecision(
                        Type,
                        _subscribers.Count,
                        msg.Offset,
                        msg.Key,
                        KeySharedBuckets);

                    return decision.IsBroadcast || decision.TargetIndex == subscriberIndex;
                }
            }
        }
    }
}