using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.RateLimiting;

// ── Rate Limiter Interface ────────────────────────────────────────────────────

/// <summary>
/// Token-bucket rate limiter for incoming publish and consume requests.
/// Enforces per-client, per-topic limits on message count and byte throughput.
/// <para>
/// Implementations use a sliding-window token-bucket algorithm.
/// Configure limits per client/topic pair via <see cref="SetConfig"/>,
/// then call <see cref="TryAcquireAsync"/> before each publish or consume operation.
/// </para>
/// </summary>
public interface IStreamRateLimiter
{
    /// <summary>
    /// Attempts to acquire tokens for <paramref name="messageCount"/> messages and
    /// <paramref name="byteCount"/> bytes on behalf of <paramref name="clientId"/>.
    /// </summary>
    Task<RateLimitResult> TryAcquireAsync(
        string clientId,
        string topic,
        int    messageCount,
        long   byteCount,
        CancellationToken ct = default);

    /// <summary>Applies or replaces the rate-limit config for a client / topic pair.</summary>
    void SetConfig(string clientId, string topic, RateLimitConfig config);

    /// <summary>Removes rate-limit config for a client / topic pair.</summary>
    void RemoveConfig(string clientId, string topic);

    /// <summary>Returns the current config for a client / topic pair, or null.</summary>
    RateLimitConfig GetConfig(string clientId, string topic);
}

// ── Result ────────────────────────────────────────────────────────────────────

public sealed class RateLimitResult
{
    public bool     Allowed         { get; set; }
    public TimeSpan RetryAfter      { get; set; }
    public long     RemainingTokens { get; set; }

    public static RateLimitResult Allow(long remaining) =>
        new() { Allowed = true, RemainingTokens = remaining };

    public static RateLimitResult Deny(TimeSpan retryAfter) =>
        new() { Allowed = false, RetryAfter = retryAfter };
}

// ── Configuration ─────────────────────────────────────────────────────────────

public sealed class RateLimitConfig
{
    /// <summary>Max messages per window. Null = unlimited.</summary>
    public int? MaxMessagesPerSecond { get; set; }

    /// <summary>Max bytes per window. Null = unlimited.</summary>
    public long? MaxBytesPerSecond { get; set; }

    /// <summary>Burst multiplier — allows short spikes above the sustained rate.</summary>
    public double BurstMultiplier { get; set; } = 1.5;

    /// <summary>Sliding window size in seconds.</summary>
    public int WindowSizeSeconds { get; set; } = 1;
}
