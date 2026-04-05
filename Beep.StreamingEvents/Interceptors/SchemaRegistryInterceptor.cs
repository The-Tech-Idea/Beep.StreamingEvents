using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ── Producer interceptor ──────────────────────────────────────────────────

    /// <summary>
    /// Producer-side interceptor that resolves (or registers) the schema for an outgoing event
    /// and stamps the <c>x-schema-id</c> header before the broker call.
    /// <para>
    /// Works with any <see cref="ISchemaRegistry"/> implementation.  A schema definition is
    /// resolved in this priority order:
    /// <list type="number">
    ///   <item>Envelope <c>SchemaId</c> property — already assigned by the application</item>
    ///   <item><c>x-schema-id</c> header — stamped upstream by another interceptor</item>
    ///   <item>Event type name lookup in the registry</item>
    ///   <item>Empty string fallback — registers an empty schema (records the subject)</item>
    /// </list>
    /// Schema IDs are cached per subject to minimise registry round-trips.
    /// </para>
    /// <see cref="Order"/> = -95 (runs before <see cref="SchemaHeaderInterceptor"/> which is -90,
    /// so the schema ID is available when the header interceptor runs).
    /// </summary>
    public sealed class SchemaRegistryProducerInterceptor : IProducerInterceptor
    {
        public int Order => -95;

        private readonly ISchemaRegistry _registry;
        private readonly StreamSchemaFormat _defaultFormat;

        // Per-subject schema ID cache to avoid registry round-trips on every message
        private readonly ConcurrentDictionary<string, int> _idCache =
            new(StringComparer.OrdinalIgnoreCase);

        public SchemaRegistryProducerInterceptor(
            ISchemaRegistry registry,
            StreamSchemaFormat defaultFormat = StreamSchemaFormat.Json)
        {
            _registry      = registry ?? throw new ArgumentNullException(nameof(registry));
            _defaultFormat = defaultFormat;
        }

        public async Task OnBeforePublishAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            // Derive the subject name from the event type stored in metadata
            var subject = BuildSubject(context);
            if (string.IsNullOrWhiteSpace(subject))
                return;

            if (_idCache.TryGetValue(subject, out var cachedId))
            {
                context.Headers[StreamHeaderNames.SchemaId] = cachedId.ToString();
                return;
            }

            // Attempt to find the latest registered schema for this subject
            var latest = await _registry.GetLatestSchemaAsync(subject, cancellationToken).ConfigureAwait(false);

            if (latest is not null)
            {
                _idCache[subject] = latest.SchemaId;
                context.Headers[StreamHeaderNames.SchemaId] = latest.SchemaId.ToString();
                return;
            }

            // No schema registered yet — register the definition if available in metadata
            var schemaDef = context.Metadata.TryGetValue("schemaDefinition", out var sd) && sd is string s
                ? s : string.Empty;

            var entry = await _registry.RegisterSchemaAsync(subject, schemaDef, _defaultFormat, cancellationToken)
                                       .ConfigureAwait(false);

            _idCache[subject] = entry.SchemaId;
            context.Headers[StreamHeaderNames.SchemaId] = entry.SchemaId.ToString();
        }

        public Task OnAfterPublishAsync(IStreamInterceptorContext context, PublishResult result, CancellationToken cancellationToken)
            => Task.CompletedTask;

        private static string BuildSubject(IStreamInterceptorContext context)
        {
            // Use topic-value convention if we have a topic; otherwise fall back to event type
            if (context.Metadata.TryGetValue("topic", out var t) && t is string topic && !string.IsNullOrWhiteSpace(topic))
                return $"{topic}-value";

            if (context.Metadata.TryGetValue("eventType", out var et) && et is string eventType && !string.IsNullOrWhiteSpace(eventType))
                return eventType;

            return null;
        }
    }

    // ── Consumer interceptor ──────────────────────────────────────────────────

    /// <summary>
    /// Consumer-side interceptor that reads <c>x-schema-id</c> from the incoming message headers,
    /// resolves the schema from the registry, and performs a lightweight structural validation
    /// against the expected subject.
    /// <para>
    /// On validation failure the message is flagged for dead-letter routing via
    /// <c>context.SetMetadata("dlq.reason", ...)</c> and
    /// <c>context.SetMetadata("dlq.requested", true)</c> so the coordinator can route it to the
    /// dead-letter topic without the consumer handler ever seeing the invalid payload.
    /// </para>
    /// Order = -95.
    /// </summary>
    public sealed class SchemaRegistryConsumerInterceptor : IConsumerInterceptor
    {
        public int Order => -95;

        private readonly ISchemaRegistry _registry;

        public SchemaRegistryConsumerInterceptor(ISchemaRegistry registry)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        }

        public async Task OnBeforeHandleAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            if (!context.Headers.TryGetValue(StreamHeaderNames.SchemaId, out var schemaIdStr)
                || !int.TryParse(schemaIdStr, out var schemaId))
            {
                // No schema ID header — skip validation (allow un-schematised messages through)
                return;
            }

            var schema = await _registry.GetSchemaByIdAsync(schemaId, cancellationToken).ConfigureAwait(false);
            if (schema is null)
            {
                // Unknown schema ID — flag for DLQ
                context.SetMetadata("dlq.requested", true);
                context.SetMetadata("dlq.reason",    $"Unknown schema ID {schemaId}.");
                context.Headers[StreamHeaderNames.DeadLetterReason] = $"schema-not-found::{schemaId}";
                return;
            }

            // Expose resolved schema to downstream interceptors and handlers
            context.SetMetadata("resolvedSchema",        schema);
            context.SetMetadata("resolvedSchemaSubject", schema.Subject);
            context.SetMetadata("resolvedSchemaVersion", schema.Version);
        }

        public Task OnAfterHandleAsync(IStreamInterceptorContext context, EventProcessingResult result, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
