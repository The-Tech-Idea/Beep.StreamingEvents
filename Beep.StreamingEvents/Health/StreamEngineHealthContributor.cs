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
            var topicNames = _storage != null
                ? await _storage.ListTopicsAsync(ct).ConfigureAwait(false)
                : (IReadOnlyList<string>)Array.Empty<string>();
            var topicCount = topicNames.Count;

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

                    var detail = $"{topicCount} topic{(topicCount == 1 ? "" : "s")}, "
                               + $"{runningNodes}/{snapshots.Count} nodes running";

                    if (suspectNodes > 0)
                        detail += $", {suspectNodes} suspect";

                    if (unhealthyNodes > 0)
                        detail += $", {unhealthyNodes} unhealthy";

                    return new HealthCheckResult(status, detail);
                }
            }

            if (_cluster == null)
                return new HealthCheckResult(HealthStatus.Warning, "Cluster health sources not configured");

            var health = _cluster.GetHealth();
            var projectionStatus = health.FaultedNodes > 0 ? HealthStatus.Unhealthy : HealthStatus.Healthy;
            var projectionDetail = $"{topicCount} topic{(topicCount == 1 ? "" : "s")}, "
                                 + $"{health.HealthyNodes}/{health.TotalNodes} nodes healthy";

            if (health.FaultedNodes > 0)
                projectionDetail += $", {health.FaultedNodes} faulted";

            projectionDetail += " (cluster projection fallback)";

            return new HealthCheckResult(projectionStatus, projectionDetail);
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(HealthStatus.Unhealthy, ex.Message);
        }
    }
}
