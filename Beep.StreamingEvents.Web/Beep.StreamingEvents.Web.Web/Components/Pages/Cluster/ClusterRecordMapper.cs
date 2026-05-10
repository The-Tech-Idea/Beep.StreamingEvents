using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

internal sealed record ClusterRecordRow(
    string ClusterId,
    string Title,
    string ScopeLabel,
    string StatusText,
    string Summary,
    string Detail,
    Color StatusColor,
    bool IsCurrent,
    string Route);

internal static class ClusterRecordMapper
{
    public static IReadOnlyList<ClusterRecordRow> BuildRows(BeginnerHomeSnapshot snapshot)
    {
        var rows = new List<ClusterRecordRow>();

        if (snapshot.CurrentCluster is { } currentCluster)
        {
            var currentClusterId = string.IsNullOrWhiteSpace(currentCluster.ClusterId) ? "current" : currentCluster.ClusterId;

            rows.Add(new ClusterRecordRow(
                currentClusterId,
                string.IsNullOrWhiteSpace(currentCluster.ClusterId) ? "Current cluster" : currentCluster.ClusterId,
                "Current cluster",
                GetCurrentClusterHealth(currentCluster),
                $"{snapshot.CurrentNodeCount} node(s) · {currentCluster.TopicCount} topic(s) · {currentCluster.TotalPartitions} partition(s)",
                $"Leader {ShortText(currentCluster.LeaderNodeId, 18)} · {snapshot.HealthyNodeCount} healthy",
                GetCurrentClusterColor(currentCluster),
                true,
                NavConstants.ClusterDetail(currentClusterId)));
        }

        foreach (var remoteCluster in snapshot.RemoteClusters)
        {
            var clusterId = GetClusterId(remoteCluster.ClusterId, remoteCluster.Endpoint, remoteCluster.Region);

            rows.Add(new ClusterRecordRow(
                clusterId,
                string.IsNullOrWhiteSpace(remoteCluster.ClusterId) ? "Remote cluster" : remoteCluster.ClusterId,
                string.IsNullOrWhiteSpace(remoteCluster.Region) ? "Remote cluster" : $"Remote cluster · {remoteCluster.Region}",
                string.IsNullOrWhiteSpace(remoteCluster.HealthState) ? "Unknown" : remoteCluster.HealthState,
                string.IsNullOrWhiteSpace(remoteCluster.Role)
                    ? (remoteCluster.LastRoundTripMs is { } latency ? $"{latency:0.#} ms RTT" : "Endpoint available")
                    : remoteCluster.LastRoundTripMs is { } roleLatency
                        ? $"{remoteCluster.Role} · {roleLatency:0.#} ms RTT"
                        : remoteCluster.Role,
                string.IsNullOrWhiteSpace(remoteCluster.Endpoint)
                    ? "Open this cluster to reach its child workflows."
                    : remoteCluster.Endpoint,
                GetRemoteClusterColor(remoteCluster.HealthState),
                false,
                NavConstants.ClusterDetail(clusterId)));
        }

        return rows;
    }

    public static ClusterRecordRow? Find(BeginnerHomeSnapshot snapshot, string clusterId)
        => BuildRows(snapshot).FirstOrDefault(row => string.Equals(row.ClusterId, clusterId, StringComparison.OrdinalIgnoreCase));

    private static string GetClusterId(string? clusterId, string? endpoint, string? region)
    {
        if (!string.IsNullOrWhiteSpace(clusterId))
        {
            return clusterId;
        }

        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            return $"remote::{endpoint}";
        }

        if (!string.IsNullOrWhiteSpace(region))
        {
            return $"remote::{region}";
        }

        return "remote::unknown";
    }

    private static string GetCurrentClusterHealth(ClusterSummaryDto summary)
        => summary.OfflinePartitions > 0
            ? "Critical"
            : summary.UnderReplicatedPartitions > 0
                ? "Degraded"
                : "Healthy";

    private static Color GetCurrentClusterColor(ClusterSummaryDto summary)
        => summary.OfflinePartitions > 0
            ? Color.Error
            : summary.UnderReplicatedPartitions > 0
                ? Color.Warning
                : Color.Success;

    private static Color GetRemoteClusterColor(string? healthState)
        => healthState?.ToLowerInvariant() switch
        {
            "healthy" => Color.Success,
            "degraded" => Color.Warning,
            "critical" => Color.Error,
            _ => Color.Default
        };

    private static string ShortText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "—";
        }

        return value.Length <= maxLength ? value : value[..maxLength] + "…";
    }
}