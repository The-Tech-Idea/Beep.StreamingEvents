using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Consumer-side claim-check interceptor (Order = 50).
    /// When the <see cref="StreamHeaderNames.ClaimTicket"/> header is present, the interceptor:
    /// <list type="number">
    ///   <item>Parses the embedded <see cref="ClaimTicket"/>.</item>
    ///   <item>Retrieves the original bytes from the <see cref="IPayloadStore"/>.</item>
    ///   <item>Optionally verifies the SHA-256 checksum.</item>
    ///   <item>Stores the retrieved bytes in <c>context.Metadata["claimCheckPayloadBytes"]</c>
    ///         so the coordinator can substitute the actual payload.</item>
    ///   <item>Optionally deletes the entry from the store if <see cref="PayloadStoreOptions.EnableAutoDelete"/> is set.</item>
    /// </list>
    /// <para>
    /// If the payload is expired or the checksum fails the interceptor stamps
    /// <see cref="StreamHeaderNames.DeadLetterReason"/> and throws so the event is routed to the DLQ.
    /// </para>
    /// </summary>
    public sealed class ClaimCheckConsumerInterceptor : IConsumerInterceptor
    {
        private readonly IPayloadStore       _store;
        private readonly PayloadStoreOptions _options;

        /// <summary>Runs after tenant / schema interceptors (Order = 50).</summary>
        public int Order => 50;

        public ClaimCheckConsumerInterceptor(IPayloadStore store, PayloadStoreOptions? options = null)
        {
            _store   = store   ?? throw new ArgumentNullException(nameof(store));
            _options = options ?? new PayloadStoreOptions();
        }

        public async Task OnBeforeHandleAsync(
            IStreamInterceptorContext context,
            CancellationToken cancellationToken)
        {
            if (!context.Headers.TryGetValue(StreamHeaderNames.ClaimTicket, out var headerValue)
                || string.IsNullOrEmpty(headerValue))
                return;   // Not a claim-check message — pass through.

            ClaimTicket ticket;
            try { ticket = ClaimTicket.FromHeaderValue(headerValue); }
            catch
            {
                Dlq(context, "claim-check-invalid-ticket");
                throw new InvalidOperationException("Claim ticket header could not be parsed.");
            }

            var bytes = await _store.RetrieveAsync(ticket.ClaimId, cancellationToken).ConfigureAwait(false);
            if (bytes is null)
            {
                Dlq(context, "claim-check-not-found");
                throw new InvalidOperationException(
                    $"Claim check payload '{ticket.ClaimId}' not found or expired.");
            }

            if (_options.EnableChecksumVerification && !string.IsNullOrEmpty(ticket.Checksum))
            {
                var actual = Convert.ToHexString(SHA256.HashData(bytes.Value.Span)).ToLowerInvariant();
                if (!string.Equals(actual, ticket.Checksum, StringComparison.OrdinalIgnoreCase))
                {
                    Dlq(context, "claim-check-checksum-mismatch");
                    throw new InvalidOperationException(
                        $"Claim check checksum mismatch for '{ticket.ClaimId}'.");
                }
            }

            // Make retrieved bytes available to the coordinator for payload substitution.
            context.SetMetadata("claimCheckPayloadBytes", bytes.Value.ToArray());
            context.SetMetadata("claimCheckApplied",      true);

            if (_options.EnableAutoDelete)
                await _store.DeleteAsync(ticket.ClaimId, cancellationToken).ConfigureAwait(false);
        }

        public Task OnAfterHandleAsync(
            IStreamInterceptorContext context,
            EventProcessingResult result,
            CancellationToken cancellationToken)
            => Task.CompletedTask;

        // ── Helpers ───────────────────────────────────────────────────────────

        private static void Dlq(IStreamInterceptorContext context, string reason)
            => context.Headers[StreamHeaderNames.DeadLetterReason] = reason;
    }
}
