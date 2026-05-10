using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Cluster;

public partial class BeginnerClusterWorkspace : ComponentBase
{
    [Parameter] public string ClusterId { get; set; } = string.Empty;

    [Inject] private IBeginnerHomePageService PageService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private BeginnerHomeSnapshot _snapshot = new(null, [], 0, 0, 0, 0, 0);
    private bool _loading = true;
    private string? _loadError;

    private BeginnerClusterSummary? SelectedCluster => BuildClusterChoices().FirstOrDefault(choice => string.Equals(choice.ClusterId, ClusterId, StringComparison.OrdinalIgnoreCase));
    private IReadOnlyList<BeginnerClusterChildPageRow> ChildPageRows => SelectedCluster switch
    {
        null => [],
        { IsCurrent: true } currentCluster =>
        [
            new("Topics", "Topic list and topic setup for this cluster.", "Create topic · Review topics", NavConstants.BeginnerClusterMyTopics(currentCluster.ClusterId), "Open topics", false),
            new("Messages", "Message send and message-path checks.", "Send test message", NavConstants.BeginnerClusterSendMessage(currentCluster.ClusterId), "Open messages", false),
            new("Consumers", "Consumer groups and reader setup.", "Add consumer · Review consumers", NavConstants.BeginnerClusterMyConsumers(currentCluster.ClusterId), "Open consumers", false),
            new("Reliability", "DLQ, sagas, and outbox issues.", "Review failed messages", NavConstants.BeginnerClusterReliability(currentCluster.ClusterId), "Open reliability", false),
            new("Schemas", "Schema subjects and validation context.", "Review schemas", NavConstants.BeginnerClusterSchemas(currentCluster.ClusterId), "Open schemas", false),
            new("Guided tour", "Step-by-step walkthrough for this workflow.", "Review the guided flow", NavConstants.BeginnerClusterGettingStarted(currentCluster.ClusterId), "Open guided tour", false)
        ],
        _ =>
        [
            new("Geo-replication", "Remote cluster links, failover, and replication context.", "Inspect remote endpoint", NavConstants.GeoReplication, "Open geo-replication", true),
            new("Advanced dashboard", "Advanced monitoring and operational context for the remote cluster.", "Review cluster posture", NavConstants.Dashboard, "Open dashboard", true),
            new("Monitoring", "Metrics and observability for deeper remote analysis.", "Inspect metrics and logs", NavConstants.Monitoring, "Open monitoring", true)
        ]
    };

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

    private async Task OpenChildPageAsync(BeginnerClusterChildPageRow row)
        => await OpenRouteAsync(row.Route, row.RequiresAdvanced).ConfigureAwait(false);

    private async Task OpenRouteAsync(string route, bool requiresAdvanced)
    {
        if (requiresAdvanced)
        {
            await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        }

        Nav.NavigateTo(route);
    }

    private IReadOnlyList<BeginnerClusterSummary> BuildClusterChoices()
    {
        var choices = new List<BeginnerClusterSummary>();
        var currentCluster = _snapshot.CurrentCluster;

        if (currentCluster is not null)
        {
            var currentClusterId = string.IsNullOrWhiteSpace(currentCluster.ClusterId) ? "current" : currentCluster.ClusterId;

            choices.Add(new BeginnerClusterSummary(
                currentClusterId,
                string.IsNullOrWhiteSpace(currentCluster.ClusterId) ? "Current cluster" : currentCluster.ClusterId,
                "Current cluster",
                GetCurrentClusterHealth(currentCluster),
                $"{_snapshot.CurrentNodeCount} node(s) · {currentCluster.TopicCount} topic(s) · {currentCluster.TotalPartitions} partition(s)",
                $"Leader {ShortText(currentCluster.LeaderNodeId, 18)} · {_snapshot.HealthyNodeCount} healthy",
                GetCurrentClusterColor(currentCluster),
                true));
        }

        foreach (var remoteCluster in _snapshot.RemoteClusters)
        {
            var remoteClusterId = GetClusterId(remoteCluster.ClusterId, remoteCluster.Endpoint, remoteCluster.Region);

            choices.Add(new BeginnerClusterSummary(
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
                GetRemoteClusterColor(remoteCluster.HealthState),
                false));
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

    private sealed record BeginnerClusterSummary(
        string ClusterId,
        string Title,
        string ScopeLabel,
        string StatusText,
        string Summary,
        string Detail,
        Color StatusColor,
        bool IsCurrent);

    private sealed record BeginnerClusterChildPageRow(
        string Title,
        string Description,
        string Examples,
        string Route,
        string ActionText,
        bool RequiresAdvanced);
}