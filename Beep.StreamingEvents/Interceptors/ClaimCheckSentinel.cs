namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Sentinel placeholder written into an envelope payload after the original bytes have been
    /// offloaded to an <see cref="TheTechIdea.Beep.StreamandEvents.IPayloadStore"/> by the
    /// claim-check producer interceptor.
    /// The consumer interceptor detects this sentinel and transparently restores the original bytes.
    /// </summary>
    public sealed class ClaimCheckSentinel
    {
        /// <summary>Singleton sentinel instance.</summary>
        public static readonly ClaimCheckSentinel Instance = new ClaimCheckSentinel();

        private ClaimCheckSentinel() { }

        /// <summary>Returns <c>true</c> if <paramref name="value"/> is the <see cref="Instance"/> sentinel.</summary>
        public static bool IsClaimCheckSentinel(object? value)
            => ReferenceEquals(value, Instance);
    }
}
