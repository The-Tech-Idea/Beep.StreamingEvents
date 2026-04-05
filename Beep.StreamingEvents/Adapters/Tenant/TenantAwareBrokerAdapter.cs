using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.RateLimiting;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ── Exception ─────────────────────────────────────────────────────────────

    /// <summary>Thrown when a publish or subscribe attempt is made for a suspended tenant.</summary>
    [Serializable]
    public sealed class TenantSuspendedException : Exception
    {
        public string TenantId { get; }
        public string SuspensionReason { get; }

        public TenantSuspendedException(string tenantId, string suspensionReason)
            : base($"Tenant '{tenantId}' is suspended: {suspensionReason}")
        {
            TenantId         = tenantId;
            SuspensionReason = suspensionReason;
        }

#pragma warning disable SYSLIB0051
        private TenantSuspendedException(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            TenantId         = info.GetString(nameof(TenantId)) ?? string.Empty;
            SuspensionReason = info.GetString(nameof(SuspensionReason)) ?? string.Empty;
        }

        public override void GetObjectData(SerializationInfo info, StreamingContext context)
        {
            base.GetObjectData(info, context);
            info.AddValue(nameof(TenantId),         TenantId);
            info.AddValue(nameof(SuspensionReason), SuspensionReason);
        }
#pragma warning restore SYSLIB0051
    }

    // ── Adapter ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Decorates an <see cref="IBrokerAdapter"/> with multi-tenant isolation:
    /// <list type="bullet">
    ///   <item>Rewrites logical topic names to physical tenant-scoped names.</item>
    ///   <item>Blocks publish/subscribe for suspended tenants.</item>
    ///   <item>Enforces per-tenant publish rate limits via token-bucket logic.</item>
    ///   <item>Stamps <c>x-tenant-id</c> on every received message.</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// <para><b>P7-02 G-7 – Topic admin not tenant-scoped:</b> <see cref="TopicExistsAsync"/>,
    /// <see cref="EnsureTopicAsync"/>, and <see cref="DeleteTopicAsync"/> pass the raw topic name
    /// through to the inner adapter without tenant-scoped rewriting.  Callers must supply the
    /// physical topic name for admin operations.</para>
    /// </remarks>
    public sealed class TenantAwareBrokerAdapter : IBrokerAdapter
    {
        private readonly IBrokerAdapter          _inner;
        private readonly ITenantTopicResolver    _resolver;
        private readonly ITenantStreamRegistry   _registry;
        private readonly QuotaEnforcementService? _quotaService;
        private readonly ILogger<TenantAwareBrokerAdapter>? _logger;
        private readonly ConcurrentDictionary<string, TenantRateLimiter> _rateLimiters
            = new(StringComparer.OrdinalIgnoreCase);

        public string BrokerType => "tenant-aware";

        public TenantAwareBrokerAdapter(
            IBrokerAdapter        inner,
            ITenantTopicResolver  resolver,
            ITenantStreamRegistry registry,
            QuotaEnforcementService? quotaService = null,
            ILogger<TenantAwareBrokerAdapter>? logger = null)
        {
            _inner        = inner    ?? throw new ArgumentNullException(nameof(inner));
            _resolver     = resolver ?? throw new ArgumentNullException(nameof(resolver));
            _registry     = registry ?? throw new ArgumentNullException(nameof(registry));
            _quotaService = quotaService;
            _logger       = logger;
        }

        // ── Publish ───────────────────────────────────────────────────────────

        public async Task<PublishResult> PublishAsync(
            BrokerPublishRequest request,
            CancellationToken cancellationToken = default)
        {
            string? tenantId = ExtractTenantId(request.Headers);
            string physicalTopic = request.Topic;

            if (!string.IsNullOrEmpty(tenantId))
            {
                await EnsureTenantActiveAsync(tenantId, cancellationToken).ConfigureAwait(false);
                physicalTopic = _resolver.Resolve(tenantId, request.Topic);

                // QUOTA-1: enforce publish quota before forwarding
                if (_quotaService is not null)
                {
                    var quotaResult = _quotaService.CheckPublish(
                        tenantId, request.PayloadBytes?.Length ?? 0);
                    if (!quotaResult.Allowed)
                    {
                        if (quotaResult.Enforcement == QuotaEnforcement.Hard)
                            throw new QuotaExceededException(tenantId, quotaResult.Resource, quotaResult.Message);
                        _logger?.LogWarning(
                            "Soft quota breached for tenant '{TenantId}': {Msg}", tenantId, quotaResult.Message);
                    }
                }

                await (await GetOrCreateRateLimiterAsync(tenantId, cancellationToken).ConfigureAwait(false))
                    .AcquireAsync(cancellationToken).ConfigureAwait(false);
            }

            var routed = new BrokerPublishRequest
            {
                Topic           = physicalTopic,
                EventId         = request.EventId,
                IdempotencyKey  = request.IdempotencyKey,
                PartitionKey    = request.PartitionKey,
                PayloadBytes    = request.PayloadBytes,
                ContentType     = request.ContentType,
                Headers         = request.Headers
            };
            return await _inner.PublishAsync(routed, cancellationToken).ConfigureAwait(false);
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

        // ── Subscribe ─────────────────────────────────────────────────────────

        public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(
            BrokerSubscribeRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            string? tenantId      = _resolver.ParseTenantId(request.Topic);
            string physicalTopic  = string.IsNullOrEmpty(tenantId)
                                    ? request.Topic
                                    : _resolver.Resolve(tenantId, request.Topic);
            string consumerGroup  = string.IsNullOrEmpty(tenantId)
                                    ? request.ConsumerGroupId
                                    : _resolver.ResolveConsumerGroup(tenantId, request.ConsumerGroupId);

            // Guard: reject subscribe for suspended tenant before entering the iterator.
            if (!string.IsNullOrEmpty(tenantId))
                await EnsureTenantActiveAsync(tenantId, cancellationToken).ConfigureAwait(false);

            var routed = new BrokerSubscribeRequest
            {
                Topic           = physicalTopic,
                ConsumerGroupId = consumerGroup,
                AutoCommit      = request.AutoCommit,
                MaxConcurrency  = request.MaxConcurrency
            };

            await foreach (var msg in _inner.SubscribeAsync(routed, cancellationToken)
                               .ConfigureAwait(false))
            {
                // Stamp tenant ID on every inbound message so downstream interceptors can read it.
                if (!string.IsNullOrEmpty(tenantId))
                {
                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (msg.Headers != null)
                        foreach (var kv in msg.Headers) headers[kv.Key] = kv.Value;
                    headers[StreamHeaderNames.TenantId] = tenantId;

                    yield return new BrokerMessage
                    {
                        Topic        = msg.Topic,
                        Partition    = msg.Partition,
                        Offset       = msg.Offset,
                        EventId      = msg.EventId,
                        PayloadBytes = msg.PayloadBytes,
                        ContentType  = msg.ContentType,
                        Headers      = headers,
                        AckHandle    = msg.AckHandle
                    };
                }
                else
                {
                    yield return msg;
                }
            }
        }

        // ── Pass-through ──────────────────────────────────────────────────────

        public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default)
            => _inner.AckAsync(request, cancellationToken);

        public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default)
            => _inner.NackAsync(request, requeue, cancellationToken);

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
            => _inner.TopicExistsAsync(topic, cancellationToken);

        public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default)
            => _inner.EnsureTopicAsync(descriptor, cancellationToken);

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
            => _inner.DeleteTopicAsync(topic, cancellationToken);

        public Task ConnectAsync(CancellationToken cancellationToken = default)
            => _inner.ConnectAsync(cancellationToken);

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
            => _inner.DisconnectAsync(cancellationToken);

        // ── Helpers ───────────────────────────────────────────────────────────

        private static string? ExtractTenantId(IReadOnlyDictionary<string, string>? headers)
        {
            if (headers == null) return null;
            return headers.TryGetValue(StreamHeaderNames.TenantId, out var id) ? id : null;
        }

        private async Task EnsureTenantActiveAsync(string tenantId, CancellationToken ct)
        {
            if (!await _registry.IsTenantActiveAsync(tenantId, ct).ConfigureAwait(false))
            {
                var ctx = await _registry.GetAsync(tenantId, ct).ConfigureAwait(false);
                throw new TenantSuspendedException(tenantId, ctx?.SuspensionReason ?? "unknown");
            }
        }

        private async Task<TenantRateLimiter> GetOrCreateRateLimiterAsync(string tenantId, CancellationToken ct)
        {
            if (_rateLimiters.TryGetValue(tenantId, out var existing))
                return existing;

            var ctx = await _registry.GetAsync(tenantId, ct).ConfigureAwait(false);
            int rps = ctx?.Quota?.MaxPublishRatePerSecond ?? 0;
            var limiter = new TenantRateLimiter(rps);
            return _rateLimiters.GetOrAdd(tenantId, limiter);
        }

        // ── Token-bucket rate limiter ─────────────────────────────────────────

        private sealed class TenantRateLimiter
        {
            private readonly int           _maxPerSecond;
            private readonly SemaphoreSlim _lock = new(1, 1);
            private int              _tokensUsed;
            private DateTimeOffset   _windowStart = DateTimeOffset.UtcNow;

            public TenantRateLimiter(int maxPerSecond)
                => _maxPerSecond = maxPerSecond <= 0 ? int.MaxValue : maxPerSecond;

            public async Task AcquireAsync(CancellationToken ct)
            {
                if (_maxPerSecond == int.MaxValue) return;

                await _lock.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    var now = DateTimeOffset.UtcNow;
                    if ((now - _windowStart).TotalSeconds >= 1.0)
                    {
                        _windowStart  = now;
                        _tokensUsed   = 0;
                    }

                    if (_tokensUsed >= _maxPerSecond)
                    {
                        var waitMs = (int)(_windowStart.AddSeconds(1) - now).TotalMilliseconds;
                        if (waitMs > 0) await Task.Delay(waitMs, ct).ConfigureAwait(false);
                        _windowStart = DateTimeOffset.UtcNow;
                        _tokensUsed  = 0;
                    }
                    _tokensUsed++;
                }
                finally { _lock.Release(); }
            }
        }
    }
}
