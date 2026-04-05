using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Metrics;

[FeatureState]
public sealed record MetricsState
{
    public bool                               IsLoading      { get; init; } = false;
    public string?                            Error          { get; init; }
    public IReadOnlyList<StreamMetricDto>     CurrentMetrics { get; init; } = [];
    public Dictionary<string, MetricSeriesDto> Series        { get; init; } = [];
}
