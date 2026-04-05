using System;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Extension methods for <see cref="StreamPipelineBuilder"/> that wire built-in
    /// subsystem interceptors (claim-check, tenant isolation) with sensible defaults.
    /// </summary>
    public static class StreamPipelineBuilderExtensions
    {
        // ── Claim-check ───────────────────────────────────────────────────────

        /// <summary>
        /// Adds claim-check interceptors that offload large payloads to the given
        /// <see cref="IPayloadStore"/> and retrieve them transparently on the consumer side.
        /// <para>
        /// Producer side: when the serialized payload exceeds <paramref name="thresholdBytes"/>,
        /// the bytes are stored and replaced with a claim ticket header.
        /// </para>
        /// <para>
        /// Consumer side: when a claim ticket header is present, the bytes are retrieved
        /// from the store and checksum-verified before the handler runs.
        /// </para>
        /// </summary>
        /// <param name="builder">The pipeline builder to configure.</param>
        /// <param name="store">The payload store implementation (in-memory, blob, S3, etc.).</param>
        /// <param name="thresholdBytes">
        /// Payloads larger than this are offloaded. Default: 256 KB (256,000 bytes).
        /// </param>
        /// <param name="ttl">
        /// Optional time-to-live for stored payloads. Default: 24 hours.
        /// </param>
        /// <param name="enableAutoDelete">
        /// When <c>true</c>, the consumer deletes the stored payload after successful retrieval.
        /// Default: <c>false</c>.
        /// </param>
        /// <returns>The same builder instance for chaining.</returns>
        public static StreamPipelineBuilder UseClaimCheck(
            this StreamPipelineBuilder builder,
            IPayloadStore store,
            int thresholdBytes = 256_000,
            TimeSpan? ttl = null,
            bool enableAutoDelete = false)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(store);

            var options = new PayloadStoreOptions
            {
                SizeThresholdBytes        = thresholdBytes,
                DefaultTtl                = ttl ?? TimeSpan.FromHours(24),
                EnableChecksumVerification = true,
                EnableAutoDelete           = enableAutoDelete
            };

            builder.UseProducerInterceptor(new ClaimCheckProducerInterceptor(store, options));
            builder.UseConsumerInterceptor(new ClaimCheckConsumerInterceptor(store, options));
            return builder;
        }

        /// <summary>
        /// Adds claim-check interceptors with full <see cref="PayloadStoreOptions"/> control.
        /// </summary>
        public static StreamPipelineBuilder UseClaimCheck(
            this StreamPipelineBuilder builder,
            IPayloadStore store,
            PayloadStoreOptions options)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(store);
            ArgumentNullException.ThrowIfNull(options);

            builder.UseProducerInterceptor(new ClaimCheckProducerInterceptor(store, options));
            builder.UseConsumerInterceptor(new ClaimCheckConsumerInterceptor(store, options));
            return builder;
        }

        // ── Tenant isolation ──────────────────────────────────────────────────

        /// <summary>
        /// Adds tenant isolation interceptors that stamp and validate the <c>x-tenant-id</c>
        /// header on every message.
        /// <para>
        /// Producer side: reads tenant ID from context metadata or existing header,
        /// validates the tenant is active, and stamps the canonical header.
        /// </para>
        /// <para>
        /// Consumer side: reads the tenant header, validates the tenant is active,
        /// and populates <c>tenantId</c> in context metadata for downstream interceptors.
        /// Suspended tenants cause a dead-letter route.
        /// </para>
        /// </summary>
        /// <param name="builder">The pipeline builder to configure.</param>
        /// <param name="registry">The tenant registry implementation.</param>
        /// <returns>The same builder instance for chaining.</returns>
        public static StreamPipelineBuilder UseTenantIsolation(
            this StreamPipelineBuilder builder,
            ITenantStreamRegistry registry)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(registry);

            builder.UseProducerInterceptor(new TenantProducerInterceptor(registry));
            builder.UseConsumerInterceptor(new TenantConsumerInterceptor(registry));
            return builder;
        }
    }
}
