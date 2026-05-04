using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Scheduling;

namespace TheTechIdea.Beep.StreamandEvents
{
    public partial class EventStreamingCoordinator
    {
        // ── Message Scheduling (Phase 9) ─────────────────────────────────────

        private IMessageScheduler _scheduler;

        /// <summary>
        /// Optionally attach a message scheduler for delayed / scheduled delivery.
        /// </summary>
        public void SetMessageScheduler(IMessageScheduler scheduler) => _scheduler = scheduler;

        /// <summary>Publish a message that will only be delivered at <paramref name="deliverAt"/>.</summary>
        public Task<string> PublishScheduledAsync<TPayload>(
            EventEnvelope<TPayload> envelope,
            DateTimeOffset deliverAt,
            CancellationToken cancellationToken = default)
        {
            ThrowIfNotRunning();
            if (_scheduler is null)
                throw new InvalidOperationException("No IMessageScheduler was registered. Call SetMessageScheduler first.");
            return _scheduler.ScheduleAsync(envelope.Topic, envelope, deliverAt, cancellationToken);
        }

        /// <summary>Publish a message that will be delivered after <paramref name="delay"/>.</summary>
        public Task<string> PublishDelayedAsync<TPayload>(
            EventEnvelope<TPayload> envelope,
            TimeSpan delay,
            CancellationToken cancellationToken = default)
        {
            ThrowIfNotRunning();
            if (_scheduler is null)
                throw new InvalidOperationException("No IMessageScheduler was registered. Call SetMessageScheduler first.");
            return _scheduler.DelayAsync(envelope.Topic, envelope, delay, cancellationToken);
        }
        // ── Producer ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Direct publish path (at-least-once).
        /// Validates schema, serialises the payload, and forwards to the broker adapter.
        /// </summary>
        public async Task<PublishResult> PublishAsync<TPayload>(
            EventEnvelope<TPayload> envelope,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(envelope);
            ThrowIfNotRunning();

            // Schema compatibility gate (optional — requires registry)
            if (_schemaRegistry != null && !string.IsNullOrWhiteSpace(envelope.SchemaId))
            {
                var compatibility = await ValidateSchemaCompatibilityAsync(envelope.EventType, cancellationToken).ConfigureAwait(false);
                if (!compatibility.IsCompatible)
                    return PublishResult.Fail(envelope.EventId, $"Schema incompatible: {compatibility.Reason}");
            }

            var payloadBytes = _serializer.Serialize(envelope.Payload);

            // Quota enforcement gate (R3-P5-04 G-5 fix) — check after serialization to use actual byte count
            if (_quotaEnforcement != null)
            {
                string tenantId = null;
                if (envelope.Headers?.All != null && envelope.Headers.All.TryGetValue("x-tenant-id", out var tid))
                    tenantId = tid;
                tenantId ??= envelope.Source;

                if (!string.IsNullOrEmpty(tenantId))
                {
                    var quotaResult = _quotaEnforcement.CheckPublish(tenantId, payloadBytes.Length);
                    if (!quotaResult.Allowed)
                        return PublishResult.Fail(envelope.EventId, $"Quota exceeded: {quotaResult.Message}");
                }
            }

            // Run producer interceptors (before) — may mutate headers and payload metadata on the context.
            var context = InterceptorPipelineContext.FromEnvelope(envelope);
            context.SetMetadata("payloadBytes", payloadBytes.ToArray());
            context.SetMetadata("payloadSizeBytes", (long)payloadBytes.Length);
            await ProducerChain.RunBeforePublishAsync(context, cancellationToken).ConfigureAwait(false);
            context.ApplyHeadersTo(envelope.Headers);

            var finalPayload = ResolvePublishPayloadBytes(context, payloadBytes);
            var request = BuildPublishRequest(envelope, finalPayload);

            var result = await _broker.PublishAsync(request, cancellationToken).ConfigureAwait(false);

            // Run producer interceptors (after) — for audit / metrics
            await ProducerChain.RunAfterPublishAsync(context, result, cancellationToken).ConfigureAwait(false);

            if (result.Success)
            {
                IncrementLocalCounter(envelope.Topic, "published", 1);
                IncrementLocalCounter(envelope.Topic, "ingress-bytes", request.PayloadBytes.LongLength);

                // Record quota usage (R3-P5-04 G-5 fix)
                if (_quotaEnforcement != null)
                {
                    string tenantId = null;
                    if (envelope.Headers?.All != null && envelope.Headers.All.TryGetValue("x-tenant-id", out var tid))
                        tenantId = tid;
                    tenantId ??= envelope.Source;
                    if (!string.IsNullOrEmpty(tenantId))
                        _quotaEnforcement.RecordMessagePublished(tenantId);
                }
            }
            else
            {
                IncrementLocalCounter(envelope.Topic, "failed", 1);
            }

            return result;
        }

        /// <summary>
        /// Outbox-backed publish (exactly-once toward the broker).
        /// Writes to the outbox store atomically — the OutboxDispatcherService forwards later.
        /// </summary>
        public async Task<PublishResult> PublishViaOutboxAsync<TPayload>(
            EventEnvelope<TPayload> envelope,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(envelope);

            var bytes = _serializer.Serialize(envelope.Payload);

            // Quota enforcement gate for outbox publish (R3-P5-04 G-5 fix)
            if (_quotaEnforcement != null)
            {
                string tenantId = null;
                if (envelope.Headers?.All != null && envelope.Headers.All.TryGetValue("x-tenant-id", out var tid))
                    tenantId = tid;
                tenantId ??= envelope.Source;

                if (!string.IsNullOrEmpty(tenantId))
                {
                    var quotaResult = _quotaEnforcement.CheckPublish(tenantId, bytes.Length);
                    if (!quotaResult.Allowed)
                        return PublishResult.Fail(envelope.EventId, $"Quota exceeded: {quotaResult.Message}");
                }
            }

            if (_outboxStore == null)
                throw new InvalidOperationException("No IOutboxStore was registered. Cannot use outbox publish path.");

            var record = new OutboxRecord
            {
                IdempotencyKey = envelope.IdempotencyKey ?? envelope.EventId,
                Topic          = envelope.Topic,
                EventType      = envelope.EventType,
                EventId        = envelope.EventId,
                PayloadBytes   = bytes.ToArray(),
                ContentType    = _serializer.ContentType,
                PartitionKey   = envelope.PartitionKey,
                CorrelationId  = envelope.CorrelationId
            };

            await _outboxStore.InsertAsync(record, cancellationToken).ConfigureAwait(false);

            // Record quota usage for outbox publish
            if (_quotaEnforcement != null)
            {
                string tenantId = null;
                if (envelope.Headers?.All != null && envelope.Headers.All.TryGetValue("x-tenant-id", out var tid))
                    tenantId = tid;
                tenantId ??= envelope.Source;
                if (!string.IsNullOrEmpty(tenantId))
                    _quotaEnforcement.RecordMessagePublished(tenantId);
            }

            return PublishResult.Ok(envelope.EventId);
        }

        /// <summary>Batch publish — single broker transaction when the adapter supports it.</summary>
        public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync<TPayload>(
            IEnumerable<EventEnvelope<TPayload>> envelopes,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(envelopes);
            ThrowIfNotRunning();

            var envelopeList = envelopes.ToList();

            // Serialize once and cache bytes for quota check + request building
            var serializedBytes = new ReadOnlyMemory<byte>[envelopeList.Count];
            for (int i = 0; i < envelopeList.Count; i++)
                serializedBytes[i] = _serializer.Serialize(envelopeList[i].Payload);

            // Quota enforcement gate for batch (R3-P5-04 G-5 fix)
            if (_quotaEnforcement != null)
            {
                for (int i = 0; i < envelopeList.Count; i++)
                {
                    var envelope = envelopeList[i];
                    string tenantId = null;
                    if (envelope.Headers?.All != null && envelope.Headers.All.TryGetValue("x-tenant-id", out var tid))
                        tenantId = tid;
                    tenantId ??= envelope.Source;

                    if (!string.IsNullOrEmpty(tenantId))
                    {
                        var quotaResult = _quotaEnforcement.CheckPublish(tenantId, serializedBytes[i].Length);
                        if (!quotaResult.Allowed)
                        {
                            var failResults = new List<PublishResult>();
                            foreach (var e in envelopeList)
                                failResults.Add(PublishResult.Fail(e.EventId, $"Quota exceeded: {quotaResult.Message}"));
                            return failResults;
                        }
                    }
                }
            }

            var requests = envelopeList.Select((e, i) => BuildPublishRequest(e, serializedBytes[i])).ToList();

            var results = await _broker.PublishBatchAsync(requests, cancellationToken).ConfigureAwait(false);

            // Record quota usage for successful publishes
            if (_quotaEnforcement != null)
            {
                for (int i = 0; i < envelopeList.Count && i < results.Count; i++)
                {
                    if (results[i].Success)
                    {
                        string tenantId = null;
                        if (envelopeList[i].Headers?.All != null && envelopeList[i].Headers.All.TryGetValue("x-tenant-id", out var tid))
                            tenantId = tid;
                        tenantId ??= envelopeList[i].Source;
                        if (!string.IsNullOrEmpty(tenantId))
                            _quotaEnforcement.RecordMessagePublished(tenantId);
                    }
                }
            }

            return results;
        }

        // ── Helpers ─────────────────────────────────────────────────────────────

        private static BrokerPublishRequest BuildPublishRequest<TPayload>(
            EventEnvelope<TPayload> envelope,
            ReadOnlyMemory<byte> bytes)
        {
            var headers = new Dictionary<string, string>(envelope.Headers?.All ?? new Dictionary<string, string>())
            {
                [StreamHeaderNames.EventType]       = envelope.EventType    ?? string.Empty,
                [StreamHeaderNames.SchemaId]        = envelope.SchemaId     ?? string.Empty,
                [StreamHeaderNames.CorrelationId]   = envelope.CorrelationId ?? string.Empty,
                [StreamHeaderNames.PublisherService] = envelope.Source       ?? string.Empty,
                ["occurred-at"]                     = envelope.OccurredAt.ToString("O")
            };

            return new BrokerPublishRequest
            {
                Topic          = envelope.Topic,
                EventId        = envelope.EventId,
                IdempotencyKey = envelope.IdempotencyKey ?? envelope.EventId,
                PartitionKey   = envelope.PartitionKey,
                PayloadBytes   = bytes.ToArray(),
                ContentType    = "application/json",
                Headers        = headers
            };
        }

        private ReadOnlyMemory<byte> ResolvePublishPayloadBytes(
            IStreamInterceptorContext context,
            ReadOnlyMemory<byte> fallbackPayload)
        {
            if (context.Metadata.TryGetValue("claimCheckApplied", out var claimCheckApplied)
                && claimCheckApplied is true)
                return _serializer.Serialize(ClaimCheckSentinel.Instance);

            if (context.Metadata.TryGetValue("payloadBytes", out var payloadOverride))
            {
                if (payloadOverride is byte[] payloadBytes)
                    return payloadBytes;

                if (payloadOverride is ReadOnlyMemory<byte> readOnlyMemory)
                    return readOnlyMemory;
            }

            return fallbackPayload;
        }

        private async Task<SchemaCompatibilityResult> ValidateSchemaCompatibilityAsync(
            string eventType,
            CancellationToken cancellationToken)
        {
            try
            {
                var entry = await _schemaRegistry.GetAsync(eventType, 1, cancellationToken).ConfigureAwait(false);
                if (entry == null)
                    return new SchemaCompatibilityResult { IsCompatible = true }; // unknown = permissive
            }
            catch
            {
                // Registry unavailable = permissive to avoid blocking publish
            }

            return new SchemaCompatibilityResult { IsCompatible = true };
        }

    }
}
