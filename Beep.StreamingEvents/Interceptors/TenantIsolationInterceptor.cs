using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ── Producer ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Producer-side tenant isolation interceptor.
    /// Runs at Order = −100 so it stamps tenant headers before all other interceptors.
    /// <para>
    /// The interceptor reads the tenant ID from <c>context.Metadata["tenantId"]</c>; when found it:
    /// <list type="bullet">
    ///   <item>Validates that the tenant is active (reads <c>x-tenant-id</c> header when metadata key is absent).</item>
    ///   <item>Stamps <see cref="StreamHeaderNames.TenantId"/> into the outgoing header bag.</item>
    ///   <item>Checks <c>context.Metadata["payloadSizeBytes"]</c> against the tenant's
    ///         <see cref="TenantQuotaPolicy.MessageSizeLimitBytes"/> when the value is available.</item>
    /// </list>
    /// </para>
    /// </summary>
    public sealed class TenantProducerInterceptor : IProducerInterceptor
    {
        private readonly ITenantStreamRegistry _registry;

        /// <summary>Runs before schema / correlation interceptors (Order = −100).</summary>
        public int Order => -100;

        public TenantProducerInterceptor(ITenantStreamRegistry registry)
            => _registry = registry ?? throw new ArgumentNullException(nameof(registry));

        public async Task OnBeforePublishAsync(
            IStreamInterceptorContext context,
            CancellationToken cancellationToken)
        {
            // Resolve tenant ID from context metadata first, then fall back to existing header.
            string? tenantId = null;
            if (context.Metadata.TryGetValue("tenantId", out var metaTid) && metaTid is string s && !string.IsNullOrEmpty(s))
                tenantId = s;
            else if (context.Headers.TryGetValue(StreamHeaderNames.TenantId, out var headerTid))
                tenantId = headerTid;

            if (string.IsNullOrEmpty(tenantId)) return;

            // Validate tenant is active.
            if (!await _registry.IsTenantActiveAsync(tenantId, cancellationToken).ConfigureAwait(false))
            {
                var ctx = await _registry.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
                throw new TenantSuspendedException(tenantId, ctx?.SuspensionReason ?? "unknown");
            }

            // Stamp the canonical header.
            context.Headers[StreamHeaderNames.TenantId] = tenantId;

            // Optional message-size check (only when the coordinator supplies the byte count in metadata).
            if (context.Metadata.TryGetValue("payloadSizeBytes", out var sizeObj) && sizeObj is long payloadSize)
            {
                var tenantCtx = await _registry.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
                int limit = tenantCtx?.Quota?.MessageSizeLimitBytes ?? 0;
                if (limit > 0 && payloadSize > limit)
                    throw new InvalidOperationException(
                        $"Tenant '{tenantId}' payload size {payloadSize} B exceeds limit {limit} B.");
            }
        }

        public Task OnAfterPublishAsync(
            IStreamInterceptorContext context,
            PublishResult result,
            CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    // ── Consumer ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Consumer-side tenant isolation interceptor.
    /// Reads the <c>x-tenant-id</c> header, verifies the tenant is active, and populates
    /// <c>context.Metadata["tenantId"]</c> for downstream interceptors.
    /// Throws an <see cref="InvalidOperationException"/> on suspicious/suspended tenants;
    /// the pipeline converts this to a DLQ route with an appropriate reason.
    /// </summary>
    public sealed class TenantConsumerInterceptor : IConsumerInterceptor
    {
        private readonly ITenantStreamRegistry _registry;

        /// <summary>Runs before schema / correlation interceptors (Order = −100).</summary>
        public int Order => -100;

        public TenantConsumerInterceptor(ITenantStreamRegistry registry)
            => _registry = registry ?? throw new ArgumentNullException(nameof(registry));

        public async Task OnBeforeHandleAsync(
            IStreamInterceptorContext context,
            CancellationToken cancellationToken)
        {
            if (!context.Headers.TryGetValue(StreamHeaderNames.TenantId, out var tenantId)
                || string.IsNullOrEmpty(tenantId))
                return;   // Non-tenant message — pass through.

            bool isActive = await _registry.IsTenantActiveAsync(tenantId, cancellationToken)
                                           .ConfigureAwait(false);

            if (!isActive)
            {
                // Signal the pipeline to dead-letter this message.
                context.Headers[StreamHeaderNames.DeadLetterReason] = "tenant-suspended";
                throw new InvalidOperationException(
                    $"Message rejected: tenant '{tenantId}' is suspended or unknown.");
            }

            // Make tenant ID available to all downstream interceptors.
            context.SetMetadata("tenantId", tenantId);
        }

        public Task OnAfterHandleAsync(
            IStreamInterceptorContext context,
            EventProcessingResult result,
            CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
