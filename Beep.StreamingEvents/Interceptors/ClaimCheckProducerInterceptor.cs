using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Producer-side claim-check interceptor (Order = 50).
    /// When the serialised payload (provided via <c>context.Metadata["payloadBytes"]</c>) exceeds
    /// <see cref="PayloadStoreOptions.SizeThresholdBytes"/>, the interceptor:
    /// <list type="number">
    ///   <item>Stores the bytes in the configured <see cref="IPayloadStore"/>.</item>
    ///   <item>Writes a <see cref="ClaimTicket"/> to the <see cref="StreamHeaderNames.ClaimTicket"/> header.</item>
    ///   <item>Writes the original size to the <see cref="StreamHeaderNames.PayloadSizeBytes"/> header.</item>
    ///   <item>Sets <c>context.Metadata["payloadBytes"]</c> to an empty byte array
    ///         (signalling the coordinator to use the sentinel payload).</item>
    ///   <item>Sets <c>context.Metadata["claimCheckApplied"]</c> = <c>true</c>.</item>
    /// </list>
    /// <para>
    /// For claim-check to be fully transparent, the calling publish coordinator must:
    /// <list type="bullet">
    ///   <item>Serialise the event payload and store the resulting bytes in
    ///         <c>context.Metadata["payloadBytes"]</c> before running producer interceptors.</item>
    ///   <item>After interceptors return, check for <c>context.Metadata["claimCheckApplied"]</c>
    ///         and replace the payload with <see cref="ClaimCheckSentinel.Instance"/> when set.</item>
    /// </list>
    /// </para>
    /// </summary>
    public sealed class ClaimCheckProducerInterceptor : IProducerInterceptor
    {
        private readonly IPayloadStore      _store;
        private readonly PayloadStoreOptions _options;

        /// <summary>Runs after tenant / schema interceptors (Order = 50).</summary>
        public int Order => 50;

        public ClaimCheckProducerInterceptor(IPayloadStore store, PayloadStoreOptions? options = null)
        {
            _store   = store   ?? throw new ArgumentNullException(nameof(store));
            _options = options ?? new PayloadStoreOptions();
        }

        public async Task OnBeforePublishAsync(
            IStreamInterceptorContext context,
            CancellationToken cancellationToken)
        {
            // Only act if the coordinator has placed serialised bytes in metadata.
            if (!context.Metadata.TryGetValue("payloadBytes", out var raw) || raw is not byte[] payloadBytes)
                return;

            if (payloadBytes.Length <= _options.SizeThresholdBytes)
                return;   // Payload is within the size limit — pass through.

            string contentType = context.Headers.TryGetValue(StreamHeaderNames.ContentType, out var ct)
                                 ? ct : "application/octet-stream";

            var entry = await _store.StoreAsync(
                payloadBytes,
                contentType,
                _options.DefaultTtl,
                cancellationToken).ConfigureAwait(false);

            var ticket = ClaimTicket.FromEntry(entry);
            context.Headers[StreamHeaderNames.ClaimTicket]    = ticket.ToHeaderValue();
            context.Headers[StreamHeaderNames.PayloadSizeBytes] = payloadBytes.Length.ToString();

            // Signal the coordinator to replace the payload with the sentinel.
            context.SetMetadata("payloadBytes",       Array.Empty<byte>());
            context.SetMetadata("claimCheckApplied",  true);
        }

        public Task OnAfterPublishAsync(
            IStreamInterceptorContext context,
            PublishResult result,
            CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
