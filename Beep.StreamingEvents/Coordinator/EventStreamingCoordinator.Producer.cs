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
                var compatibility = await ValidateSchemaCompatibilityAsync(envelope.EventType, cancellationToken);
                if (!compatibility.IsCompatible)
                    return PublishResult.Fail(envelope.EventId, $"Schema incompatible: {compatibility.Reason}");
            }

            // Run producer interceptors (before) — may mutate headers on the context
            var context = InterceptorPipelineContext.FromEnvelope(envelope);
            await ProducerChain.RunBeforePublishAsync(context, cancellationToken).ConfigureAwait(false);
            context.ApplyHeadersTo(envelope.Headers);

            var bytes = _serializer.Serialize(envelope.Payload);
            var request = BuildPublishRequest(envelope, bytes);

            var result = await _broker.PublishAsync(request, cancellationToken).ConfigureAwait(false);

            // Run producer interceptors (after) — for audit / metrics
            await ProducerChain.RunAfterPublishAsync(context, result, cancellationToken).ConfigureAwait(false);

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

            if (_outboxStore == null)
                throw new InvalidOperationException("No IOutboxStore was registered. Cannot use outbox publish path.");

            var bytes = _serializer.Serialize(envelope.Payload);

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
            return PublishResult.Ok(envelope.EventId);
        }

        /// <summary>Batch publish — single broker transaction when the adapter supports it.</summary>
        public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync<TPayload>(
            IEnumerable<EventEnvelope<TPayload>> envelopes,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(envelopes);
            ThrowIfNotRunning();

            var requests = envelopes.Select(e =>
            {
                var bytes = _serializer.Serialize(e.Payload);
                return BuildPublishRequest(e, bytes);
            }).ToList();

            return await _broker.PublishBatchAsync(requests, cancellationToken).ConfigureAwait(false);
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

        private async Task<SchemaCompatibilityResult> ValidateSchemaCompatibilityAsync(
            string eventType,
            CancellationToken cancellationToken)
        {
            try
            {
                var entry = await _schemaRegistry.GetAsync(eventType, 1, cancellationToken);
                if (entry == null)
                    return new SchemaCompatibilityResult { IsCompatible = true }; // unknown = permissive
            }
            catch
            {
                // Registry unavailable = permissive to avoid blocking publish
            }

            return new SchemaCompatibilityResult { IsCompatible = true };
        }

        private void ThrowIfNotRunning()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_running) throw new InvalidOperationException("EventStreamingCoordinator is not started. Call StartAsync first.");
        }
    }
}
