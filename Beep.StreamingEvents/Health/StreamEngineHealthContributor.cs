using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Health;

/// <summary>
/// Reports stream-engine health using watchdog-backed node liveness when available.
/// Falls back to the cluster summary projection when watchdog snapshots are unavailable.
/// </summary>
public sealed class StreamEngineHealthContributor : IHealthContributor
{
    private readonly IBeepStreamCluster? _cluster;
    private readonly IStreamStorageProvider? _storage;
    private readonly IStreamWatchdog? _watchdog;

    public string Name => "Stream Engine";

    public StreamEngineHealthContributor(
        IBeepStreamCluster? cluster = null,
        IStreamStorageProvider? storage = null,
        IStreamWatchdog? watchdog = null)
    {
        _cluster = cluster;
        _storage = storage;
        _watchdog = watchdog;
    }

    public async Task<HealthCheckResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            var topicSummary = await GetTopicSummaryAsync(ct).ConfigureAwait(false);

            if (_watchdog != null)
            {
                var snapshots = _watchdog.GetAllHealth().Values.ToList();
                if (snapshots.Count > 0)
                {
                    var runningNodes = snapshots.Count(s => s.Status == NodeStatus.Running);
                    var suspectNodes = snapshots.Count(s => s.Status == NodeStatus.Suspect);
                    var unhealthyNodes = snapshots.Count(s =>
                        s.Status == NodeStatus.Dead || s.Status == NodeStatus.Faulted);

                    var status = unhealthyNodes > 0
                        ? HealthStatus.Unhealthy
                        : suspectNodes > 0
                            ? HealthStatus.Warning
                            : HealthStatus.Healthy;

                    var detail = $"watchdog runtime view, {topicSummary}, "
                               + $"{runningNodes}/{snapshots.Count} nodes running";

                    if (suspectNodes > 0)
                        detail += $", {suspectNodes} suspect";

                    if (unhealthyNodes > 0)
                        detail += $", {unhealthyNodes} unhealthy";

                    return new HealthCheckResult(status, detail);
                }

                if (_cluster == null)
                    return new HealthCheckResult(
                        HealthStatus.Warning,
                        $"local runtime only, {topicSummary}; watchdog configured but no snapshots reported yet");
            }

            if (_cluster == null)
                return new HealthCheckResult(HealthStatus.Warning, $"local runtime only, {topicSummary}; cluster liveness not configured");

            var health = _cluster.GetHealth();
            var projectionStatus = MapClusterProjectionStatus(health);
            var projectionDetail = $"cluster projection fallback, {topicSummary}, "
                                 + $"{health.HealthyNodes}/{health.TotalNodes} nodes healthy";

            if (health.FaultedNodes > 0)
                projectionDetail += $", {health.FaultedNodes} faulted";

            if (_watchdog != null)
                projectionDetail += ", watchdog snapshots unavailable";

            if (health.Status != ClusterStatus.Running)
                projectionDetail += $", cluster status={health.Status}";

            return new HealthCheckResult(projectionStatus, projectionDetail);
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(HealthStatus.Unhealthy, $"stream engine health error: {ex.Message}");
        }
    }

    private async Task<string> GetTopicSummaryAsync(CancellationToken ct)
    {
        if (_storage == null)
            return "topic count unavailable";

        try
        {
            var topicNames = await _storage.ListTopicsAsync(ct).ConfigureAwait(false);
            return $"{topicNames.Count} topic{(topicNames.Count == 1 ? string.Empty : "s")}";
        }
        catch
        {
            return "topic count unavailable";
        }
    }

    private static HealthStatus MapClusterProjectionStatus(ClusterHealthSnapshot health)
    {
        if (health.FaultedNodes > 0)
            return HealthStatus.Unhealthy;

        return health.Status switch
        {
            ClusterStatus.Running when health.TotalNodes > 0 => HealthStatus.Healthy,
            ClusterStatus.Initializing or ClusterStatus.Degraded or ClusterStatus.Rebalancing or ClusterStatus.ShuttingDown => HealthStatus.Warning,
            ClusterStatus.Offline or ClusterStatus.Stopped or ClusterStatus.Error => HealthStatus.Unhealthy,
            _ => HealthStatus.Warning
        };
    }
}
