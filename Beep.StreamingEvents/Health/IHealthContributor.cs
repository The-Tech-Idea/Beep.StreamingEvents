using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Health;

// ── Status ─────────────────────────────────────────────────────────────────

public enum HealthStatus
{
    Healthy   = 0,
    Warning   = 1,
    Unhealthy = 2
}

// ── Result ─────────────────────────────────────────────────────────────────

public sealed record HealthCheckResult(HealthStatus Status, string Detail);

// ── Contributor interface ──────────────────────────────────────────────────

/// <summary>
/// Implemented by each component that participates in the health check.
/// </summary>
public interface IHealthContributor
{
    string Name { get; }
    Task<HealthCheckResult> CheckAsync(CancellationToken ct = default);
}
