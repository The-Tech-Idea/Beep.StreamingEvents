using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Health;

/// <summary>
/// Reports consumer group health using lag-monitor snapshots when available.
/// Falls back to the cluster health projection only when no lag monitor is configured.
/// </summary>
/// <remarks>
/// <para><b>Primary source:</b> <see cref="IConsumerLagMonitor"/> (Phase 02 canonical owner: ConsumerGroupCoordinator).</para>
/// <para><b>Fallback:</b> <see cref="IBeepStreamCluster.GetHealth()"/> cluster projection when lag monitor is absent.</para>
/// <para>Produces <see cref="HealthStatus.Unhealthy"/> when the lag monitor is wired but reports zero
/// active groups while the cluster projects active consumers (stalled/crashed coordinator).</para>
/// </remarks>
public sealed class ConsumerGroupHealthContributor : IHealthContributor
{
    /// <summary>Default lag threshold above which a Warning is produced.</summary>
    public const long DefaultWarnPendingThreshold = 10_000;

    private readonly IConsumerLagMonitor? _lagMonitor;
    private readonly IBeepStreamCluster? _cluster;
    private readonly long _warnPendingThreshold;

    public string Name => "Consumer Groups";

    /// <summary>
    /// Creates a new consumer group health contributor.
    /// </summary>
    /// <param name="lagMonitor">Primary lag data source (canonical owner: ConsumerGroupCoordinator).</param>
    /// <param name="cluster">Fallback cluster projection, used when <paramref name="lagMonitor"/> is null.</param>
    /// <param name="warnPendingThreshold">
    /// Total pending message count above which the contributor reports <see cref="HealthStatus.Warning"/>.
    /// Defaults to <see cref="DefaultWarnPendingThreshold"/> (10,000). Override per-deployment for
    /// high-throughput topics where higher lag is expected.
    /// </param>
    public ConsumerGroupHealthContributor(
        IConsumerLagMonitor? lagMonitor = null,
        IBeepStreamCluster? cluster = null,
        long warnPendingThreshold = DefaultWarnPendingThreshold)
    {
        _lagMonitor = lagMonitor;
        _cluster = cluster;
        _warnPendingThreshold = warnPendingThreshold > 0 ? warnPendingThreshold : DefaultWarnPendingThreshold;
    }

    public async Task<HealthCheckResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            if (_lagMonitor != null)
            {
                var reports = await _lagMonitor.GetAllLagsAsync(ct).ConfigureAwait(false);
                var activeGroups = reports.Count;
                var totalPending = reports
                    .SelectMany(r => r.Snapshots ?? Array.Empty<LagSnapshot>())
                    .Sum(s => s.Lag);

                // R3-P3-04 G2: Detect stalled coordinator — lag monitor is wired but
                // reports zero groups while the cluster projects active consumers.
                if (activeGroups == 0 && _cluster != null)
                {
                    var clusterHealth = _cluster.GetHealth();
                    var projectedGroups = clusterHealth.NodeSnapshots.Sum(n => (long)n.ActiveConsumerGroups);
                    if (projectedGroups > 0)
                    {
                        return new HealthCheckResult(HealthStatus.Unhealthy,
                            $"Lag monitor reports 0 active groups but cluster projects {projectedGroups} — possible coordinator stall");
                    }
                }

                var status = totalPending > _warnPendingThreshold ? HealthStatus.Warning : HealthStatus.Healthy;
                var detail = $"{activeGroups} active consumer group{(activeGroups == 1 ? "" : "s")}, "
                           + $"{totalPending:N0} pending message{(totalPending == 1 ? "" : "s")}";

                return new HealthCheckResult(status, detail);
            }

            if (_cluster == null)
                return new HealthCheckResult(HealthStatus.Warning, "Consumer lag monitor not configured");

            var health = _cluster.GetHealth();
            var projectedActiveGroups = health.NodeSnapshots.Sum(n => (long)n.ActiveConsumerGroups);
            var projectedPendingMessages = health.NodeSnapshots.Sum(n => n.PendingMessages);

            var projectedStatus = projectedPendingMessages > _warnPendingThreshold ? HealthStatus.Warning : HealthStatus.Healthy;
            var projectedDetail = $"{projectedActiveGroups} active consumer group{(projectedActiveGroups == 1 ? "" : "s")}, "
                                + $"{projectedPendingMessages:N0} pending message{(projectedPendingMessages == 1 ? "" : "s")}";

            if (projectedActiveGroups == 0 && projectedPendingMessages == 0)
                projectedDetail += " (cluster projection fallback)";

            return new HealthCheckResult(projectedStatus, projectedDetail);
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(HealthStatus.Unhealthy, ex.Message);
        }
    }
}
