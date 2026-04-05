using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Metrics;

public static class MetricsReducers
{
    [ReducerMethod(typeof(LoadCurrentMetricsAction))]
    public static MetricsState OnLoad(MetricsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static MetricsState OnLoadSuccess(MetricsState state, LoadCurrentMetricsSuccessAction action) =>
        state with { IsLoading = false, CurrentMetrics = action.Metrics };

    [ReducerMethod]
    public static MetricsState OnLoadFailed(MetricsState state, LoadCurrentMetricsFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static MetricsState OnLoadSeriesSuccess(MetricsState state, LoadMetricSeriesSuccessAction action) =>
        state with { Series = action.Series };

    [ReducerMethod]
    public static MetricsState OnLoadSeriesFailed(MetricsState state, LoadMetricSeriesFailedAction action) =>
        state with { Error = action.Error };

    // ── SignalR push: replace current metrics with live snapshot ──────────────
    [ReducerMethod]
    public static MetricsState OnPushSnapshot(MetricsState state, PushMetricsSnapshotAction action) =>
        state with { CurrentMetrics = action.Metrics };
}
