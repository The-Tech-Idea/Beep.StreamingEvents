using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Services.Beginner;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Home;

public partial class BeginnerHome : ComponentBase
{
    [Inject] private IBeginnerHomePageService PageService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private BeginnerHomeSnapshot _snapshot = new(null, [], 0, 0, 0, 0, 0);
    private bool _loading = true;
    private string? _loadError;

    private IReadOnlyList<BeginnerClusterChoice> ClusterChoices => BuildClusterChoices();
    private bool HasClusters => ClusterChoices.Count > 0;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var loadResult = await PageService.LoadSnapshotAsync().ConfigureAwait(false);
            _snapshot = loadResult.Snapshot;
            _loadError = loadResult.ErrorMessage;
        }
        catch
        {
            _loadError = "We could not load the cluster workspace. Start the ApiService or AppHost, then refresh this page.";
        }
        finally
        {
            _loading = false;
        }
    }

    private void OpenClusterWorkspace(BeginnerClusterChoice cluster)
        => Nav.NavigateTo(cluster.Route);

    private IReadOnlyList<BeginnerClusterChoice> BuildClusterChoices()
    {
        var choices = new List<BeginnerClusterChoice>();
        var currentCluster = _snapshot.CurrentCluster;

        if (currentCluster is not null)
        {
            var currentNodeCount = _snapshot.CurrentNodeCount;
            var healthyNodeCount = _snapshot.HealthyNodeCount;
            var currentClusterId = string.IsNullOrWhiteSpace(currentCluster.ClusterId) ? "current" : currentCluster.ClusterId;

            choices.Add(new BeginnerClusterChoice(
                currentClusterId,
                string.IsNullOrWhiteSpace(currentCluster.ClusterId) ? "Current cluster" : currentCluster.ClusterId,
                "Current cluster",
                GetCurrentClusterHealth(currentCluster),
                $"{currentNodeCount} node(s) · {currentCluster.TopicCount} topic(s) · {currentCluster.TotalPartitions} partition(s)",
                $"Leader {ShortText(currentCluster.LeaderNodeId, 18)} · {healthyNodeCount} healthy",
                NavConstants.BeginnerCluster(currentClusterId),
                GetCurrentClusterColor(currentCluster),
                "Open cluster"));
        }

        foreach (var remoteCluster in _snapshot.RemoteClusters)
        {
            var remoteClusterId = GetClusterId(remoteCluster.ClusterId, remoteCluster.Endpoint, remoteCluster.Region);

            choices.Add(new BeginnerClusterChoice(
                remoteClusterId,
                string.IsNullOrWhiteSpace(remoteCluster.ClusterId) ? "Remote cluster" : remoteCluster.ClusterId,
                string.IsNullOrWhiteSpace(remoteCluster.Region) ? "Remote cluster" : $"Remote cluster · {remoteCluster.Region}",
                string.IsNullOrWhiteSpace(remoteCluster.HealthState) ? "Unknown" : remoteCluster.HealthState,
                string.IsNullOrWhiteSpace(remoteCluster.Role)
                    ? (remoteCluster.LastRoundTripMs is { } latency ? $"{latency:0.#} ms RTT" : "Endpoint available")
                    : remoteCluster.LastRoundTripMs is { } roleLatency
                        ? $"{remoteCluster.Role} · {roleLatency:0.#} ms RTT"
                        : remoteCluster.Role,
                string.IsNullOrWhiteSpace(remoteCluster.Endpoint)
                    ? "Open geo-replication for endpoint details."
                    : remoteCluster.Endpoint,
                NavConstants.BeginnerCluster(remoteClusterId),
                GetRemoteClusterColor(remoteCluster.HealthState),
                "Open cluster"));
        }

        return choices;
    }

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

    private sealed record BeginnerClusterChoice(
        string ClusterId,
        string Title,
        string ScopeLabel,
        string StatusText,
        string Summary,
        string Detail,
        string Route,
        Color StatusColor,
        string OpenText);
}
