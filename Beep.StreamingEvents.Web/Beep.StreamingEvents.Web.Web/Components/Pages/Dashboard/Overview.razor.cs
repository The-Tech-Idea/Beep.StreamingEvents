using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Store.Cluster;
using Beep.StreamingEvents.Web.Web.Store.Metrics;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;

public sealed partial class Overview : FluxorComponent
{
    [Inject] private IState<ClusterState> ClusterState  { get; set; } = default!;
    [Inject] private IState<MetricsState> MetricsState  { get; set; } = default!;
    [Inject] private IDispatcher          Dispatcher    { get; set; } = default!;

    private System.Timers.Timer? _refreshTimer;
    private bool     _disposed;
    private DateTime _lastRefresh = DateTime.Now;

    // ── Computed health properties ────────────────────────────────────────────
    private int HealthyNodeCount      => ClusterState.Value.Summary?.Nodes.Count(n => n.Status is "Running" or "RUNNING") ?? 0;
    private int OfflineNodeCount      => ClusterState.Value.Summary?.Nodes.Count(n => n.Status is not ("Running" or "RUNNING")) ?? 0;
    private int UnderReplicatedCount  => ClusterState.Value.Summary?.UnderReplicatedPartitions ?? 0;
    private int OfflinePartitionCount => ClusterState.Value.Summary?.OfflinePartitions ?? 0;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        RefreshData();
        StartRefreshTimer();
    }

    private void RefreshNow()
    {
        RefreshData();
        InvokeAsync(StateHasChanged);
    }

    private void RefreshData()
    {
        _lastRefresh = DateTime.Now;
        Dispatcher.Dispatch(new LoadClusterAction());
        Dispatcher.Dispatch(new LoadCurrentMetricsAction());
        Dispatcher.Dispatch(new LoadMetricSeriesAction(
            [UiConstants.MetricKeyMessagesIn, UiConstants.MetricKeyMessagesOut]));
    }

    private void StartRefreshTimer()
    {
        _refreshTimer = new System.Timers.Timer(UiConstants.ChartRefreshMs);
        _refreshTimer.Elapsed += (_, _) =>
        {
            _lastRefresh = DateTime.Now;
            Dispatcher.Dispatch(new LoadCurrentMetricsAction());
            Dispatcher.Dispatch(new LoadMetricSeriesAction(
                [UiConstants.MetricKeyMessagesIn, UiConstants.MetricKeyMessagesOut]));
            InvokeAsync(StateHasChanged);
        };
        _refreshTimer.AutoReset = true;
        _refreshTimer.Start();
    }

    private MetricSeriesDto? GetSeries(string key) =>
        MetricsState.Value.Series.TryGetValue(key, out var s) ? s : null;

    private int? GetTrend(string key)
    {
        var series = GetSeries(key);
        if (series?.Points is not { Count: >= 2 } pts) return null;
        var last  = pts[^1].Value;
        var prev  = pts[^2].Value;
        return last > prev * 1.05 ? 1 : last < prev * 0.95 ? -1 : 0;
    }

    private static string FormatBytes(double bytes) => (long)bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB/s",
        >= 1_048_576     => $"{bytes / 1_048_576.0:F1} MB/s",
        >= 1_024         => $"{bytes / 1_024.0:F1} KB/s",
        _                => $"{(long)bytes} B/s"
    };

    private static string FormatCount(double count) => (long)count switch
    {
        >= 1_000_000 => $"{count / 1_000_000.0:F1}M",
        >= 1_000     => $"{count / 1_000.0:F1}k",
        _            => ((long)count).ToString()
    };

    public new async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _refreshTimer?.Stop();
        _refreshTimer?.Dispose();
        await base.DisposeAsync();
    }
}
