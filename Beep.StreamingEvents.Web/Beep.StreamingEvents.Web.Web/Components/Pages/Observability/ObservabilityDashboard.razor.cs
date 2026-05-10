using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Store.Observability;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Observability;

public sealed partial class ObservabilityDashboard : FluxorComponent, IDisposable
{
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Observability();

    [Inject] private IState<ObservabilityState> _state         { get; set; } = default!;
    [Inject] private IDispatcher                Dispatcher     { get; set; } = default!;
    [Inject] private IJSRuntime                 JS             { get; set; } = default!;
    [Inject] private ISnackbar                  Snackbar       { get; set; } = default!;
    [Inject] private IPollingPageService        Polling        { get; set; } = default!;

    // ── Auto-refresh ──────────────────────────────────────────────────────
    private int _refreshInterval;   // 0 = off
    private bool _isExportingSnapshot;
    private bool CanExportSnapshot => _state.Value.CurrentMetrics.Count > 0
        || _state.Value.Series.Count > 0
        || _state.Value.Nodes.Count > 0
        || _state.Value.Capabilities.Count > 0
        || _state.Value.AlertRules.Count > 0;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        // Only load on init if polling is already enabled; otherwise wait for the
        // admin to click Refresh explicitly (or enable polling from Admin → Services).
        if (_state.Value.IsLoading || _state.Value.CurrentMetrics.Count > 0)
            return;  // already populated from a previous navigation
        // Dispatch only when the admin has enabled polling — consistent with other dashboards.
        // The page shows a "Refresh" button so the user can load data on demand.
    }

    // ── KPI helpers ───────────────────────────────────────────────────────────
    private IReadOnlyList<StreamMetricDto> _publishedMetrics =>
        _state.Value.CurrentMetrics.Where(m => m.Name.EndsWith(".published")).ToList();

    private double _messagesIn  => _publishedMetrics.Sum(m => m.Value);
    private double _messagesOut => _state.Value.CurrentMetrics.Where(m => m.Name.EndsWith(".consumed")).Sum(m => m.Value);
    private double _totalLag    => _state.Value.CurrentMetrics.Where(m => m.Name.EndsWith(".lag")).Sum(m => m.Value);
    private int _enabledCapabilities => _state.Value.Capabilities.Count(c => c.IsEnabled);
    private int _liveCapabilities => _state.Value.Capabilities.Count(c => IsAvailability(c, "Live"));
    private int _optionalCapabilities => _state.Value.Capabilities.Count(c => IsAvailability(c, "Optional"));
    private int _restrictedCapabilities => _state.Value.Capabilities.Count(c => IsAvailability(c, "Restricted"));
    private DateTimeOffset? _capabilityEvaluatedAt => _state.Value.Capabilities.MaxBy(c => c.EvaluatedAt)?.EvaluatedAt;

    // ── Chart data ────────────────────────────────────────────────────────────
    private string[] _chartLabels => _state.Value.Series.Values
        .FirstOrDefault()?.Points.Select(p => p.Timestamp.ToString("HH:mm:ss")).ToArray()
        ?? ["—"];

    private IReadOnlyList<AdminCapabilityDto> _orderedCapabilities =>
        _state.Value.Capabilities
            .OrderBy(c => AvailabilityRank(c.Availability))
            .ThenBy(c => c.DisplayName)
            .ToList();

    private List<ChartSeries<double>> _rateSeries
    {
        get
        {
            var series = new List<ChartSeries<double>>();

            if (_state.Value.Series.TryGetValue("messages_in_rate", out var inSeries))
                series.Add(new ChartSeries<double> { Name = "In", Data = inSeries.Points.Select(p => p.Value).ToList() });

            if (_state.Value.Series.TryGetValue("messages_out_rate", out var outSeries))
                series.Add(new ChartSeries<double> { Name = "Out", Data = outSeries.Points.Select(p => p.Value).ToList() });

            // Fallback: derive from CurrentMetrics as single-point snapshot
            if (series.Count == 0 && _messagesIn > 0)
            {
                series.Add(new ChartSeries<double> { Name = "In",  Data = new List<double> { _messagesIn } });
                series.Add(new ChartSeries<double> { Name = "Out", Data = new List<double> { _messagesOut } });
            }

            return series;
        }
    }

    private List<ChartSeries<double>> _lagSeries
    {
        get
        {
            if (_state.Value.Series.TryGetValue("consumer_lag", out var s))
                return [new ChartSeries<double> { Name = "Consumer Lag", Data = s.Points.Select(p => p.Value).ToList() }];

            var lag = _totalLag;
            return lag > 0 ? [new ChartSeries<double> { Name = "Consumer Lag", Data = new List<double> { lag } }] : [];
        }
    }

    // ── Topic metrics table ───────────────────────────────────────────────────
    private IEnumerable<TopicMetricRow> _topicRows
    {
        get
        {
            var topics = _state.Value.CurrentMetrics
                .Where(m => m.Labels.TryGetValue("topic", out _))
                .GroupBy(m => m.Labels["topic"])
                .OrderBy(g => g.Key);

            return topics.Select(g => new TopicMetricRow(
                g.Key,
                g.FirstOrDefault(m => m.Name.EndsWith(".published"))?.Value ?? 0,
                g.FirstOrDefault(m => m.Name.EndsWith(".consumed"))?.Value  ?? 0,
                g.FirstOrDefault(m => m.Name.EndsWith(".lag"))?.Value       ?? 0));
        }
    }

    private static MudBlazor.Color CapabilityColor(string availability) => availability.ToLowerInvariant() switch
    {
        "live" => MudBlazor.Color.Success,
        "optional" => MudBlazor.Color.Warning,
        "restricted" => MudBlazor.Color.Info,
        _ => MudBlazor.Color.Default
    };

    private static int AvailabilityRank(string availability) => availability.ToLowerInvariant() switch
    {
        "live" => 0,
        "optional" => 1,
        "restricted" => 2,
        _ => 3
    };

    private static bool IsAvailability(AdminCapabilityDto capability, string availability) =>
        string.Equals(capability.Availability, availability, StringComparison.OrdinalIgnoreCase);

    // ── Actions ───────────────────────────────────────────────────────────────
    private void Refresh() =>
        Dispatcher.Dispatch(new LoadObservabilitySnapshotAction(_state.Value.TimeRange));

    private Task RefreshAsync()
    {
        Refresh();
        return Task.CompletedTask;
    }

    private Task ExportSnapshotJsonAsync()
    {
        if (!CanExportSnapshot)
        {
            Snackbar.Add("No observability snapshot is currently loaded to export.", Severity.Info);
            return Task.CompletedTask;
        }

        var snapshot = new
        {
            ExportedAtUtc = DateTimeOffset.UtcNow,
            Dashboard = "observability",
            TimeRange = _state.Value.TimeRange,
            AutoRefreshSeconds = _refreshInterval,
            CurrentMetrics = _state.Value.CurrentMetrics,
            Series = _state.Value.Series
                .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(pair => pair.Key, pair => pair.Value),
            TopicMetrics = _topicRows
                .Select(row => new
                {
                    Topic = row.TopicName,
                    row.Published,
                    row.Consumed,
                    row.Lag,
                })
                .ToArray(),
            Nodes = _state.Value.Nodes,
            Capabilities = _orderedCapabilities,
            AlertRules = _state.Value.AlertRules,
            Summary = new
            {
                MessagesInPerSecond = _messagesIn,
                MessagesOutPerSecond = _messagesOut,
                TotalConsumerLag = _totalLag,
                EnabledCapabilities = _enabledCapabilities,
                LiveCapabilities = _liveCapabilities,
                OptionalCapabilities = _optionalCapabilities,
                RestrictedCapabilities = _restrictedCapabilities,
                CapabilityEvaluatedAt = _capabilityEvaluatedAt,
            },
        };

        return ExportSnapshotAsync(
            "observability-snapshot",
            snapshot,
            "Exported the observability snapshot as JSON.");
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

    private void SetTimeRange(string range)
    {
        Dispatcher.Dispatch(new SetObservabilityTimeRangeAction(range));
        Dispatcher.Dispatch(new LoadObservabilitySnapshotAction(range));
    }

    private void SetRefreshInterval(int seconds)
    {
        _refreshInterval = seconds;
        _ = Polling.StopAsync();
        if (seconds <= 0) return;

        Polling.Start(
            pollingEnabledCheck: () => true,
            onDataTick: () =>
            {
                InvokeAsync(() => Dispatcher.Dispatch(
                    new LoadObservabilitySnapshotAction(_state.Value.TimeRange)));
                return Task.CompletedTask;
            },
            onUiTick: () => Task.CompletedTask,
            dataInterval: TimeSpan.FromSeconds(seconds));
    }

    // ── Disposal ──────────────────────────────────────────────────────────────
    void IDisposable.Dispose() => _ = Polling.StopAsync();
}

/// <summary>Simple projection used for the topic metrics table row.</summary>
internal sealed record TopicMetricRow(string TopicName, double Published, double Consumed, double Lag);
