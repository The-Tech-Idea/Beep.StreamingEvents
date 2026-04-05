using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Observability;

public static class ObservabilityReducers
{
    // ── Snapshot loading ──────────────────────────────────────────────────────

    [ReducerMethod]
    public static ObservabilityState OnLoad(ObservabilityState state, LoadObservabilitySnapshotAction action) =>
        state with { IsLoading = true, Error = null, TimeRange = action.TimeRange };

    [ReducerMethod]
    public static ObservabilityState OnLoadSuccess(ObservabilityState state, LoadObservabilitySnapshotSuccessAction action) =>
        state with
        {
            IsLoading      = false,
            CurrentMetrics = action.Metrics,
            Series         = action.Series,
            Nodes          = action.Nodes,
            Capabilities   = action.Capabilities
        };

    [ReducerMethod]
    public static ObservabilityState OnLoadFailed(ObservabilityState state, LoadObservabilitySnapshotFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    // ── Time range ────────────────────────────────────────────────────────────

    [ReducerMethod]
    public static ObservabilityState OnSetTimeRange(ObservabilityState state, SetObservabilityTimeRangeAction action) =>
        state with { TimeRange = action.TimeRange };

    // ── Alert rules ───────────────────────────────────────────────────────────

    [ReducerMethod(typeof(LoadAlertRulesAction))]
    public static ObservabilityState OnLoadAlerts(ObservabilityState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ObservabilityState OnLoadAlertsSuccess(ObservabilityState state, LoadAlertRulesSuccessAction action) =>
        state with { IsLoading = false, AlertRules = action.Rules };

    [ReducerMethod]
    public static ObservabilityState OnLoadAlertsFailed(ObservabilityState state, LoadAlertRulesFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static ObservabilityState OnCreateAlertSuccess(ObservabilityState state, CreateAlertRuleSuccessAction action) =>
        state with { AlertRules = [.. state.AlertRules, action.Rule] };

    [ReducerMethod]
    public static ObservabilityState OnToggleMuteSuccess(ObservabilityState state, ToggleAlertMuteSuccessAction action) =>
        state with
        {
            AlertRules = state.AlertRules
                .Select(r => r.RuleId == action.Rule.RuleId ? action.Rule : r)
                .ToList()
        };

    // ── SignalR push: replace current metrics with live snapshot ──────────────
    [ReducerMethod]
    public static ObservabilityState OnPushMetrics(ObservabilityState state, PushMetricsUpdateAction action) =>
        state with { CurrentMetrics = action.Metrics };
}
