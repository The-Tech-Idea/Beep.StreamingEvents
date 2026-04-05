using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Store.Observability;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Observability;

public sealed partial class ObservabilityDashboard : FluxorComponent, IDisposable
{
    [Inject] private IState<ObservabilityState> _state { get; set; } = default!;
    [Inject] private IDispatcher Dispatcher { get; set; } = default!;

    // ── Auto-refresh ──────────────────────────────────────────────────────────
    private int _refreshInterval;   // 0 = off
    private System.Threading.Timer? _timer;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Dispatcher.Dispatch(new LoadObservabilitySnapshotAction(_state.Value.TimeRange));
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

    private List<ChartSeries> _rateSeries
    {
        get
        {
            var series = new List<ChartSeries>();

            if (_state.Value.Series.TryGetValue("messages_in_rate", out var inSeries))
                series.Add(new ChartSeries { Name = "In", Data = inSeries.Points.Select(p => p.Value).ToArray() });

            if (_state.Value.Series.TryGetValue("messages_out_rate", out var outSeries))
                series.Add(new ChartSeries { Name = "Out", Data = outSeries.Points.Select(p => p.Value).ToArray() });

            // Fallback: derive from CurrentMetrics as single-point snapshot
            if (series.Count == 0 && _messagesIn > 0)
            {
                series.Add(new ChartSeries { Name = "In",  Data = [_messagesIn] });
                series.Add(new ChartSeries { Name = "Out", Data = [_messagesOut] });
            }

            return series;
        }
    }

    private List<ChartSeries> _lagSeries
    {
        get
        {
            if (_state.Value.Series.TryGetValue("consumer_lag", out var s))
                return [new ChartSeries { Name = "Consumer Lag", Data = s.Points.Select(p => p.Value).ToArray() }];

            var lag = _totalLag;
            return lag > 0 ? [new ChartSeries { Name = "Consumer Lag", Data = [lag] }] : [];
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

    private void SetTimeRange(string range)
    {
        Dispatcher.Dispatch(new SetObservabilityTimeRangeAction(range));
        Dispatcher.Dispatch(new LoadObservabilitySnapshotAction(range));
    }

    private void SetRefreshInterval(int seconds)
    {
        _refreshInterval = seconds;
        _timer?.Dispose();
        _timer = null;

        if (seconds > 0)
        {
            _timer = new System.Threading.Timer(_ =>
            {
                InvokeAsync(() => Dispatcher.Dispatch(
                    new LoadObservabilitySnapshotAction(_state.Value.TimeRange)));
            },
            state: null,
            dueTime: TimeSpan.FromSeconds(seconds),
            period: TimeSpan.FromSeconds(seconds));
        }
    }

    // ── Disposal ──────────────────────────────────────────────────────────────
    void IDisposable.Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}

/// <summary>Simple projection used for the topic metrics table row.</summary>
internal sealed record TopicMetricRow(string TopicName, double Published, double Consumed, double Lag);
