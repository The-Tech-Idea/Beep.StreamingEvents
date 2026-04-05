using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Store.Metrics;

public sealed record LoadCurrentMetricsAction;
public sealed record LoadCurrentMetricsSuccessAction(IReadOnlyList<StreamMetricDto> Metrics);
public sealed record LoadCurrentMetricsFailedAction(string Error);

public sealed record LoadMetricSeriesAction(IEnumerable<string> MetricNames);
public sealed record LoadMetricSeriesSuccessAction(Dictionary<string, MetricSeriesDto> Series);
public sealed record LoadMetricSeriesFailedAction(string Error);

// ── SignalR push ──────────────────────────────────────────────────────────────
public sealed record PushMetricsSnapshotAction(IReadOnlyList<StreamMetricDto> Metrics);
