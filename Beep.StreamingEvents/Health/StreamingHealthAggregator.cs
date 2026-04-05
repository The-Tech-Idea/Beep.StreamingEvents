using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Health;

/// <summary>
/// Aggregates results from all registered <see cref="IHealthContributor"/> instances
/// and computes a single top-level cluster health status.
/// </summary>
/// <remarks>
/// <para>Created per R3-P3-04 G4 to provide a canonical default aggregate for hosts
/// that serve health/liveness endpoints. Each host registers contributors via DI;
/// this aggregator handles the fan-out and status roll-up.</para>
/// <para>Top-level status = <c>Max(contributor.Status)</c> — a single Unhealthy
/// contributor marks the entire aggregate as Unhealthy.</para>
/// </remarks>
public sealed class StreamingHealthAggregator
{
    private readonly IReadOnlyList<IHealthContributor> _contributors;

    public StreamingHealthAggregator(IEnumerable<IHealthContributor> contributors)
    {
        _contributors = (contributors ?? throw new ArgumentNullException(nameof(contributors))).ToList();
    }

    /// <summary>
    /// Runs all contributors in parallel and returns the aggregate result.
    /// </summary>
    public async Task<AggregateHealthResult> CheckAllAsync(CancellationToken ct = default)
    {
        var tasks = _contributors.Select(async c =>
        {
            try
            {
                return await c.CheckAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return new HealthCheckResult(HealthStatus.Unhealthy, $"{c.Name}: {ex.Message}");
            }
        }).ToList();

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var entries = new List<HealthContributorEntry>(_contributors.Count);
        for (int i = 0; i < _contributors.Count; i++)
        {
            entries.Add(new HealthContributorEntry(_contributors[i].Name, results[i]));
        }

        var topLevelStatus = entries.Count > 0
            ? (HealthStatus)entries.Max(e => (int)e.Result.Status)
            : HealthStatus.Healthy;

        return new AggregateHealthResult(topLevelStatus, entries);
    }
}

/// <summary>Entry pairing a contributor name with its result.</summary>
public sealed record HealthContributorEntry(string ContributorName, HealthCheckResult Result);

/// <summary>Top-level aggregate of all contributor results.</summary>
public sealed record AggregateHealthResult(HealthStatus Status, IReadOnlyList<HealthContributorEntry> Entries);
