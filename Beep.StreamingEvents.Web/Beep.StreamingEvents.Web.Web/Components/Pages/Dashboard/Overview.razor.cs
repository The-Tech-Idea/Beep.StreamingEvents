using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using Beep.StreamingEvents.Web.Web.Store.Cluster;
using Beep.StreamingEvents.Web.Web.Store.Connectivity;
using Beep.StreamingEvents.Web.Web.Store.SignalRConnection;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;

public sealed partial class Overview : FluxorComponent, IAsyncDisposable
{
    [Inject] private IStreamingAdminClient             AdminClient       { get; set; } = default!;
    [Inject] private IState<ClusterState>            ClusterState      { get; set; } = default!;
    [Inject] private IState<SignalRConnectionState>  SignalRState      { get; set; } = default!;
    [Inject] private IState<ConnectivityState>       ConnectivityState { get; set; } = default!;
    [Inject] private IDispatcher                     Dispatcher        { get; set; } = default!;
    [Inject] private IPollingPageService             Polling           { get; set; } = default!;

    private bool _disposed;
    private bool _isLoading;
    private string? _error;
    private HubConnectionState _signalRState = HubConnectionState.Disconnected;
    private ClusterSummaryDto? _summary;
    private IReadOnlyList<NodeSummaryDto> _snapshotNodes = [];

    private bool ShowOverviewSkeletons => _isLoading && Summary is null;
    private bool IsRefreshDisabled => _isLoading;
    private ClusterSummaryDto? Summary => _summary;
    private IReadOnlyList<NodeSummaryDto> SnapshotNodes => _snapshotNodes;
    private IReadOnlyList<OverviewClusterRow> ClusterRows => Summary is null
        ? []
        :
        [
            new(
                ShortText(Summary.ClusterId, 18),
                ClusterHealthLabel,
                Summary.NodeCount.ToString("N0"),
                HealthyNodeCount.ToString("N0"),
                Summary.TopicCount.ToString("N0"),
                Summary.TotalPartitions.ToString("N0"),
                string.IsNullOrWhiteSpace(Summary.ClusterId) ? NavConstants.Cluster : NavConstants.ClusterDetail(Summary.ClusterId),
                "Open cluster")
        ];
    private IReadOnlyList<OverviewAttentionRow> AttentionRows => Summary is null
        ? []
        :
        [
            new(
                "Health",
                ClusterHealthLabel,
                Summary.OfflinePartitions > 0
                    ? $"{Summary.OfflinePartitions:N0} partition(s) are offline and need immediate attention."
                    : Summary.UnderReplicatedPartitions > 0
                        ? $"{Summary.UnderReplicatedPartitions:N0} partition(s) are under replicated."
                        : "No cluster-wide partition alerts are visible right now.",
                ClusterHealthColor),
            new(
                "Leader",
                ShortText(Summary.LeaderNodeId, 18),
                $"{HealthyNodeCount:N0} healthy node(s) out of {SnapshotNodes.Count:N0} currently visible.",
                Color.Secondary),
            new(
                "Ingress",
                OverviewPageHelpers.FormatCount(Summary.MessagesInPerSec),
                $"{OverviewPageHelpers.FormatBytes(Summary.BytesInPerSec)} incoming throughput.",
                Color.Info),
            new(
                "Egress",
                OverviewPageHelpers.FormatCount(Summary.MessagesOutPerSec),
                $"{OverviewPageHelpers.FormatBytes(Summary.BytesOutPerSec)} outgoing throughput.",
                Color.Info)
        ];
    private int HealthyNodeCount => SnapshotNodes.Count(node => IsHealthyNode(node.Status));
    private int OfflineNodeCount => SnapshotNodes.Count - HealthyNodeCount;
    private string ClusterHealthLabel => Summary switch
    {
        null => "Unknown",
        { OfflinePartitions: > 0 } => "Critical",
        { UnderReplicatedPartitions: > 0 } => "Degraded",
        _ => "Healthy"
    };
    private Color ClusterHealthColor => Summary switch
    {
        null => Color.Default,
        { OfflinePartitions: > 0 } => Color.Error,
        { UnderReplicatedPartitions: > 0 } => Color.Warning,
        _ => Color.Success
    };
    private Color SignalRColor => _signalRState switch
    {
        HubConnectionState.Connected => Color.Success,
        HubConnectionState.Reconnecting => Color.Warning,
        _ => Color.Error
    };

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _signalRState = SignalRState.Value.ConnectionState;

        Polling.Start(
            pollingEnabledCheck: () => ConnectivityState.Value.PollingEnabled,
            onDataTick: RefreshDataAsync,
            onUiTick: async () =>
            {
                _signalRState = SignalRState.Value.ConnectionState;
                await InvokeAsync(StateHasChanged);
            });

        if (Summary is null)
        {
            _ = RefreshDataAsync();
        }

        SubscribeToAction<SetPollingEnabledAction>(action =>
        {
            if (!action.Enabled)
            {
                return;
            }

            _ = RefreshDataAsync();
        });
    }

    private Task RefreshNowAsync()
        => RefreshDataAsync();

    private async Task RefreshDataAsync()
    {
        Polling.MarkRefreshed();
        _isLoading = true;
        _error = null;

        try
        {
            var summaryTask = AdminClient.GetClusterSummaryAsync();
            var nodesTask = AdminClient.GetNodesAsync();

            await Task.WhenAll(summaryTask, nodesTask).ConfigureAwait(false);

            var summaryResult = await summaryTask.ConfigureAwait(false);
            var nodesResult = await nodesTask.ConfigureAwait(false);

            var loadedSummary = summaryResult.IsSuccess ? summaryResult.Value : null;
            var loadedNodes = nodesResult.IsSuccess && nodesResult.Value is not null
                ? nodesResult.Value
                : [];

            if (loadedSummary is null)
            {
                _error = summaryResult.ErrorMessage ?? "Failed to load cluster summary";
            }
            else
            {
                _summary = loadedSummary with
                {
                    NodeCount = loadedNodes.Count,
                    Nodes = loadedNodes
                };
            }

            if (!nodesResult.IsSuccess)
            {
                _error ??= nodesResult.ErrorMessage ?? "Failed to load node inventory";
            }

            _snapshotNodes = loadedNodes;

            if (_summary is null && loadedNodes.Count == 0)
            {
                _snapshotNodes = [];
            }
        }
        catch (Exception ex)
        {
            _summary = null;
            _snapshotNodes = [];
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private static bool IsHealthyNode(string? status)
        => string.Equals(status, "Running", StringComparison.OrdinalIgnoreCase);

    private static string ShortText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "—";
        }

        return value.Length <= maxLength ? value : value[..maxLength] + "…";
    }

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await Polling.StopAsync();
        await base.DisposeAsync();
    }
}

internal sealed record OverviewClusterRow(
    string Cluster,
    string Health,
    string Nodes,
    string HealthyNodes,
    string Topics,
    string Partitions,
    string Route,
    string ActionText);

internal sealed record OverviewAttentionRow(
    string Label,
    string Value,
    string Detail,
    Color Color,
    string? Badge = null);
