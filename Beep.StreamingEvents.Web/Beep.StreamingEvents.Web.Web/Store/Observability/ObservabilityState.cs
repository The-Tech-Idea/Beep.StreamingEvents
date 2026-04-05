using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Observability;

[FeatureState]
public sealed record ObservabilityState
{
    public bool                                IsLoading     { get; init; } = false;
    public string?                             Error         { get; init; }
    public IReadOnlyList<StreamMetricDto>      CurrentMetrics { get; init; } = [];
    public Dictionary<string, MetricSeriesDto> Series         { get; init; } = [];
    public IReadOnlyList<NodeSummaryDto>        Nodes          { get; init; } = [];
    public IReadOnlyList<AdminCapabilityDto>    Capabilities   { get; init; } = [];
    public IReadOnlyList<AlertRuleDto>          AlertRules     { get; init; } = [];
    public string                               TimeRange      { get; init; } = "15m";
}
