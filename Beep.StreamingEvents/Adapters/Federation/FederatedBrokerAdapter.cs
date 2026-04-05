using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// <see cref="IBrokerAdapter"/> that routes publish and subscribe calls across multiple
    /// named broker adapters using a <see cref="BrokerRoutingTable"/>.
    /// Also implements <see cref="IBrokerFederation"/> so callers can inspect and extend the
    /// federation at runtime.
    /// <para>Topic mirroring is supported via <see cref="StartMirrorAsync"/> and
    /// <see cref="StopMirrorAsync"/>.</para>
    /// </summary>
    /// <remarks>
    /// <para><b>P7-02 G-5 – AckRegistry cleanup:</b> After <see cref="AckAsync"/> or
    /// <see cref="NackAsync"/> completes successfully the handle is removed from the
    /// internal <c>_ackRegistry</c>.  A size cap (<c>AckRegistryMaxSize</c>) with trimming
    /// provides an additional safety net against unbounded growth.</para>
    /// <para><b>P7-02 G-8 – Subscribe binding:</b> <see cref="SubscribeAsync"/> resolves the
    /// target broker when the subscription starts.  If <see cref="UpdateRoutingTable"/> is called
    /// while a subscription is active, existing streams continue against the previously-resolved
    /// broker until the iterator is disposed.</para>
    /// </remarks>
    public sealed class FederatedBrokerAdapter : IBrokerAdapter, IBrokerFederation, IAsyncDisposable
    {
        private readonly ConcurrentDictionary<string, IBrokerAdapter> _adapters;
        private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeMirrors
            = new(StringComparer.OrdinalIgnoreCase);
        // Track which broker handled each AckHandle so Ack/Nack can be forwarded correctly.
        private readonly ConcurrentDictionary<object, string> _ackRegistry = new();
        private const int AckRegistryMaxSize = 10_000;

        private BrokerRoutingTable _routing;

        public string BrokerType => "federated";

        // ── IBrokerFederation ─────────────────────────────────────────────────

        public BrokerRoutingTable RoutingTable => _routing;
        public IEnumerable<string> RegisteredBrokerNames => _adapters.Keys;

        public void RegisterAdapter(string brokerName, IBrokerAdapter adapter)
        {
            if (string.IsNullOrEmpty(brokerName)) throw new ArgumentNullException(nameof(brokerName));
            _adapters[brokerName] = adapter ?? throw new ArgumentNullException(nameof(adapter));
        }

        public IBrokerAdapter GetAdapterByName(string brokerName)
        {
            if (!_adapters.TryGetValue(brokerName, out var adapter))
                throw new KeyNotFoundException($"No broker adapter registered under name '{brokerName}'.");
            return adapter;
        }

        public IBrokerAdapter ResolveAdapter(string topicName)
            => GetAdapterByName(_routing.Resolve(topicName));

        // ── Constructor ───────────────────────────────────────────────────────

        /// <param name="routingTable">Initial routing table. Can be replaced via <see cref="UpdateRoutingTable"/>.</param>
        /// <param name="adapters">Named adapters keyed by broker name.</param>
        public FederatedBrokerAdapter(
            BrokerRoutingTable routingTable,
            IDictionary<string, IBrokerAdapter> adapters)
        {
            _routing  = routingTable ?? throw new ArgumentNullException(nameof(routingTable));
            _adapters = new ConcurrentDictionary<string, IBrokerAdapter>(
                            adapters ?? throw new ArgumentNullException(nameof(adapters)),
                            StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Atomically replaces the routing table with a new one.</summary>
        public void UpdateRoutingTable(BrokerRoutingTable newTable)
            => _routing = newTable ?? throw new ArgumentNullException(nameof(newTable));

        // ── IBrokerAdapter — Publish ──────────────────────────────────────────

        public Task<PublishResult> PublishAsync(
            BrokerPublishRequest request,
            CancellationToken cancellationToken = default)
            => ResolveAdapter(request.Topic).PublishAsync(request, cancellationToken);

        public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync(
            IEnumerable<BrokerPublishRequest> requests,
            CancellationToken cancellationToken = default)
        {
            // Group by target broker, then publish each group as a batch in parallel.
            var groups = new Dictionary<string, List<BrokerPublishRequest>>(StringComparer.OrdinalIgnoreCase);
            foreach (var req in requests)
            {
                var name = _routing.Resolve(req.Topic);
                if (!groups.TryGetValue(name, out var list)) groups[name] = list = new List<BrokerPublishRequest>();
                list.Add(req);
            }

            var tasks = groups.Select(g => _adapters[g.Key].PublishBatchAsync(g.Value, cancellationToken));
            var all   = await Task.WhenAll(tasks).ConfigureAwait(false);
            return all.SelectMany(x => x).ToList();
        }

        // ── IBrokerAdapter — Subscribe ────────────────────────────────────────

        public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(
            BrokerSubscribeRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var adapter     = ResolveAdapter(request.Topic);
            var brokerName  = _routing.Resolve(request.Topic);

            await foreach (var msg in adapter.SubscribeAsync(request, cancellationToken).ConfigureAwait(false))
            {
                if (msg.AckHandle != null)
                {
                    _ackRegistry[msg.AckHandle] = brokerName;
                    if (_ackRegistry.Count > AckRegistryMaxSize)
                        TrimAckRegistry();
                }
                yield return msg;
            }
        }

        // ── IBrokerAdapter — Ack/Nack ─────────────────────────────────────────

        public async Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default)
        {
            var adapter = ResolveByAckHandle(request.AckHandle, request.Topic);
            await adapter.AckAsync(request, cancellationToken).ConfigureAwait(false);
            // P7-02 G-5: remove the ack-handle from the registry after forwarding to prevent unbounded growth.
            if (request.AckHandle != null)
                _ackRegistry.TryRemove(request.AckHandle, out _);
        }

        public async Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default)
        {
            var adapter = ResolveByAckHandle(request.AckHandle, request.Topic);
            await adapter.NackAsync(request, requeue, cancellationToken).ConfigureAwait(false);
            // P7-02 G-5: remove the ack-handle from the registry after forwarding to prevent unbounded growth.
            if (request.AckHandle != null)
                _ackRegistry.TryRemove(request.AckHandle, out _);
        }

        // ── IBrokerAdapter — Topic admin ──────────────────────────────────────

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
            => ResolveAdapter(topic).TopicExistsAsync(topic, cancellationToken);

        public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default)
            => ResolveAdapter(descriptor.TopicName).EnsureTopicAsync(descriptor, cancellationToken);

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
            => ResolveAdapter(topic).DeleteTopicAsync(topic, cancellationToken);

        // ── IBrokerAdapter — Lifecycle ────────────────────────────────────────

        public Task ConnectAsync(CancellationToken cancellationToken = default)
            => Task.WhenAll(_adapters.Values.Select(a => a.ConnectAsync(cancellationToken)));

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
            => Task.WhenAll(_adapters.Values.Select(a => a.DisconnectAsync(cancellationToken)));

        // ── Topic mirroring ───────────────────────────────────────────────────

        /// <summary>
        /// Starts a background mirror that reads events from the source broker
        /// and republishes them to the target broker.
        /// </summary>
        public Task StartMirrorAsync(TopicMirrorConfig config, CancellationToken ct = default)
        {
            if (config is null) throw new ArgumentNullException(nameof(config));
            if (_activeMirrors.ContainsKey(config.MirrorName))
                return Task.CompletedTask;   // Already running.

            var cts = new CancellationTokenSource();
            _activeMirrors[config.MirrorName] = cts;

            var source = GetAdapterByName(config.SourceBrokerName);
            var target = GetAdapterByName(config.TargetBrokerName);

            _ = RunMirrorAsync(config, source, target, cts.Token);
            return Task.CompletedTask;
        }

        /// <summary>Stops a running topic mirror.</summary>
        public Task StopMirrorAsync(string mirrorName, CancellationToken ct = default)
        {
            if (_activeMirrors.TryRemove(mirrorName, out var cts))
                cts.Cancel();
            return Task.CompletedTask;
        }

        private static async Task RunMirrorAsync(
            TopicMirrorConfig config,
            IBrokerAdapter source,
            IBrokerAdapter target,
            CancellationToken ct)
        {
            var backoffSeconds = 1;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var subscribeReq = new BrokerSubscribeRequest
                    {
                        Topic           = config.TopicFilter,   // Adapter must handle glob/exact.
                        ConsumerGroupId = config.ConsumerGroupId,
                        AutoCommit      = true
                    };

                    await foreach (var msg in source.SubscribeAsync(subscribeReq, ct).ConfigureAwait(false))
                    {
                        var publishReq = new BrokerPublishRequest
                        {
                            Topic        = msg.Topic,
                            EventId      = msg.EventId,
                            PartitionKey = config.PreservePartitionKey ? msg.EventId : null,
                            PayloadBytes = msg.PayloadBytes,
                            ContentType  = msg.ContentType,
                            Headers      = msg.Headers
                        };
                        await target.PublishAsync(publishReq, ct).ConfigureAwait(false);
                    }

                    // Stream ended normally — restart immediately without back-off.
                    backoffSeconds = 1;
                }
                catch (OperationCanceledException) { return; }
                catch
                {
                    // Transient error; apply capped exponential back-off before restarting.
                    var delay = TimeSpan.FromSeconds(backoffSeconds);
                    backoffSeconds = Math.Min(backoffSeconds * 2, 60);
                    try { await Task.Delay(delay, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return; }
                }
            }
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        public async ValueTask DisposeAsync()
        {
            foreach (var cts in _activeMirrors.Values)
                cts.Cancel();
            _activeMirrors.Clear();
            await DisconnectAsync().ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private void TrimAckRegistry()
        {
            // Remove oldest-enumerated entries until the dict is within the size cap.
            foreach (var key in _ackRegistry.Keys.Take(_ackRegistry.Count - AckRegistryMaxSize))
                _ackRegistry.TryRemove(key, out _);
        }

        private IBrokerAdapter ResolveByAckHandle(object? ackHandle, string topic)
        {
            if (ackHandle != null && _ackRegistry.TryGetValue(ackHandle, out var name))
                return GetAdapterByName(name);
            return ResolveAdapter(topic);
        }
    }
}
