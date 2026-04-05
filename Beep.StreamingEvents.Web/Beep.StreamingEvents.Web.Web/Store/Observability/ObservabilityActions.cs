using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Observability;

// ── Snapshot ──────────────────────────────────────────────────────────────────
public sealed record LoadObservabilitySnapshotAction(string TimeRange = "15m");

public sealed record LoadObservabilitySnapshotSuccessAction(
    IReadOnlyList<StreamMetricDto>      Metrics,
    Dictionary<string, MetricSeriesDto> Series,
    IReadOnlyList<NodeSummaryDto>       Nodes,
    IReadOnlyList<AdminCapabilityDto>   Capabilities);

public sealed record LoadObservabilitySnapshotFailedAction(string Error);

// ── Time range ────────────────────────────────────────────────────────────────
public sealed record SetObservabilityTimeRangeAction(string TimeRange);

// ── Alert rules ───────────────────────────────────────────────────────────────
public sealed record LoadAlertRulesAction;
public sealed record LoadAlertRulesSuccessAction(IReadOnlyList<AlertRuleDto> Rules);
public sealed record LoadAlertRulesFailedAction(string Error);

public sealed record CreateAlertRuleAction(AlertRuleCreateViewModel Vm);
public sealed record CreateAlertRuleSuccessAction(AlertRuleDto Rule);
public sealed record CreateAlertRuleFailedAction(string Error);

public sealed record ToggleAlertMuteAction(string RuleId);
public sealed record ToggleAlertMuteSuccessAction(AlertRuleDto Rule);
public sealed record ToggleAlertMuteFailedAction(string Error);

// ── SignalR push ──────────────────────────────────────────────────────────────
public sealed record PushMetricsUpdateAction(IReadOnlyList<StreamMetricDto> Metrics);
