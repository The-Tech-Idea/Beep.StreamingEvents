using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Metrics;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using Beep.StreamingEvents.Web.Web.Store.Connectivity;
using Beep.StreamingEvents.Web.Web.Store.Metrics;
using Beep.StreamingEvents.Web.Web.Store.Cluster;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Metrics;

public sealed partial class MetricsDashboard : FluxorComponent, IAsyncDisposable
{
    private const string ConsumerLagMetricKey = "consumer_lag";
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Metrics();

    [Inject] private IDispatcher Dispatcher { get; set; } = default!;
    [Inject] private IState<MetricsState> MetricsState { get; set; } = default!;
    [Inject] private IState<ClusterState> ClusterState { get; set; } = default!;
    [Inject] private IState<ConnectivityState> ConnectivityState { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IPollingPageService Polling { get; set; } = default!;
    [Inject] private IMetricsDomainService MetricsDomain { get; set; } = default!;

    private bool _disposed;
    private bool _isExportingSnapshot;
    private bool CanExportSnapshot => MetricsState.Value.CurrentMetrics.Count > 0 || MetricsState.Value.Series.Count > 0;

    private IReadOnlyList<TopicMetricRow> TopicRows => MetricsDomain.BuildTopicRows(MetricsState.Value.CurrentMetrics);

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Polling.Start(
            pollingEnabledCheck: () => ConnectivityState.Value.PollingEnabled,
            onDataTick: () => { LoadData(); return Task.CompletedTask; },
            onUiTick: () => InvokeAsync(StateHasChanged));
        // When admin enables polling, trigger an immediate data load.
        SubscribeToAction<SetPollingEnabledAction>(a => { if (a.Enabled) LoadData(); });
    }

    private void LoadData()
    {
        Polling.MarkRefreshed();
        Dispatcher.Dispatch(new LoadCurrentMetricsAction());
        Dispatcher.Dispatch(new LoadMetricSeriesAction([
            UiConstants.MetricKeyMessagesIn,
            UiConstants.MetricKeyMessagesOut,
            ConsumerLagMetricKey
        ]));
        Dispatcher.Dispatch(new LoadClusterAction());
    }

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        return Task.CompletedTask;
    }

    private void RefreshNow()
    {
        LoadData();
        InvokeAsync(StateHasChanged);
    }

    private Task RefreshNowAsync()
    {
        RefreshNow();
        return Task.CompletedTask;
    }

    private Task ExportSnapshotJsonAsync()
    {
        if (!CanExportSnapshot)
        {
            Snackbar.Add("No metrics are currently loaded to export.", Severity.Info);
            return Task.CompletedTask;
        }

        var snapshot = new
        {
            ExportedAtUtc = DateTimeOffset.UtcNow,
            Dashboard = "cluster-metrics",
            LastRefreshLocal = Polling.LastRefresh,
            SecondsSinceRefresh = Polling.SecondsSinceRefresh,
            CurrentMetrics = MetricsState.Value.CurrentMetrics,
            Series = MetricsState.Value.Series
                .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(pair => pair.Key, pair => pair.Value),
            TopicMetrics = TopicRows
                .Select(row => new
                {
                    Topic = row.TopicName,
                    row.Published,
                    row.Consumed,
                    row.Lag,
                })
                .ToArray(),
            ClusterSummary = ClusterState.Value.Summary,
            LiveNodeStatuses = ClusterState.Value.LiveNodeStatuses,
        };

        return ExportSnapshotAsync(
            "cluster-metrics-snapshot",
            snapshot,
            "Exported the cluster metrics snapshot as JSON.");
    }

    private async Task ExportSnapshotAsync<TSnapshot>(string baseName, TSnapshot snapshot, string successMessage)
    {
        if (_isExportingSnapshot)
            return;

        _isExportingSnapshot = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = TableExportHelpers.ToJson(snapshot);
            var fileName = TableExportHelpers.BuildFileName(baseName, "json");

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, "application/json").ConfigureAwait(false);
            Snackbar.Add(successMessage, Severity.Success);
        }
        finally
        {
            _isExportingSnapshot = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private double GetMetricValue(string key)
    {
        var metric = MetricsState.Value.CurrentMetrics.FirstOrDefault(m =>
            m.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
        return metric?.Value ?? 0;
    }

    private static string FormatCount(double value) => (long)value switch
    {
        >= 1_000_000 => $"{value / 1_000_000.0:F1}M",
        >= 1_000     => $"{value / 1_000.0:F1}k",
        _            => ((long)value).ToString()
    };

    private static string FormatBytes(double bytes) => (long)bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB/s",
        >= 1_048_576     => $"{bytes / 1_048_576.0:F1} MB/s",
        >= 1_024         => $"{bytes / 1_024.0:F1} KB/s",
        _                => $"{(long)bytes} B/s"
    };

    private int? GetTrend(string key)
    {
        if (!MetricsState.Value.Series.TryGetValue(key, out var series)) return null;
        var pts = series.Points;
        if (pts.Count < 2) return null;
        var last = pts[^1].Value;
        var prev = pts[^2].Value;
        if (prev == 0) return null;
        return last > prev * 1.05 ? 1 : last < prev * 0.95 ? -1 : 0;
    }

    private MetricSeriesDto? GetSeries(string key) =>
        MetricsState.Value.Series.TryGetValue(key, out var s) ? s : null;

    private string[] GetChartLabels(params string[] keys)
    {
        foreach (var key in keys)
        {
            if (GetSeries(key)?.Points is { Count: > 0 } points)
                return points.Select(point => point.Timestamp.ToLocalTime().ToString("HH:mm:ss")).ToArray();
        }

        return [];
    }

    private List<ChartSeries<double>> GetTrafficSeries()
    {
        var series = new List<ChartSeries<double>>();

        if (GetSeries(UiConstants.MetricKeyMessagesIn)?.Points is { Count: > 0 } messagesIn)
        {
            series.Add(new ChartSeries<double>
            {
                Name = "Messages In",
                Data = messagesIn.Select(point => point.Value).ToList()
            });
        }

        if (GetSeries(UiConstants.MetricKeyMessagesOut)?.Points is { Count: > 0 } messagesOut)
        {
            series.Add(new ChartSeries<double>
            {
                Name = "Messages Out",
                Data = messagesOut.Select(point => point.Value).ToList()
            });
        }

        return series;
    }

    private List<ChartSeries<double>> GetLagSeries()
    {
        if (GetSeries(ConsumerLagMetricKey)?.Points is not { Count: > 0 } lagPoints)
            return [];

        return [new ChartSeries<double>
        {
            Name = "Consumer Lag",
            Data = lagPoints.Select(point => point.Value).ToList()
        }];
    }

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await Polling.StopAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }
}
