using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Store.Cluster;
using Beep.StreamingEvents.Web.Web.Store.SignalRConnection;
using Beep.StreamingEvents.Web.Contracts.Services;
using Fluxor;
using Microsoft.AspNetCore.SignalR.Client;

namespace Beep.StreamingEvents.Web.Web.Store.Metrics;

public sealed class MetricsEffects(IStreamingAdminClient client)
{
    private static readonly TimeSpan LiveRefreshThrottle = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ConnectedRefreshThrottle = TimeSpan.FromSeconds(2);
    private DateTime _lastLiveRefreshUtc = DateTime.MinValue;
    private DateTime _lastConnectedRefreshUtc = DateTime.MinValue;

    [EffectMethod(typeof(LoadCurrentMetricsAction))]
    public async Task HandleLoad(IDispatcher dispatcher)
    {
        var result = await client.GetCurrentMetricsAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadCurrentMetricsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadCurrentMetricsFailedAction(result.ErrorMessage ?? "Failed to load metrics"));
    }

    [EffectMethod]
    public async Task HandleLoadSeries(LoadMetricSeriesAction action, IDispatcher dispatcher)
    {
        var result = await client.GetMetricSeriesAsync(action.MetricNames).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadMetricSeriesSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadMetricSeriesFailedAction(result.ErrorMessage ?? "Failed to load metric series"));
    }

    [EffectMethod]
    public Task HandlePushSnapshot(PushMetricsSnapshotAction action, IDispatcher dispatcher)
    {
        var now = DateTime.UtcNow;
        if (now - _lastLiveRefreshUtc < LiveRefreshThrottle)
            return Task.CompletedTask;

        _lastLiveRefreshUtc = now;
        dispatcher.Dispatch(new LoadClusterAction());
        dispatcher.Dispatch(new LoadCurrentMetricsAction());
        dispatcher.Dispatch(new LoadMetricSeriesAction(
            [UiConstants.MetricKeyMessagesIn, UiConstants.MetricKeyMessagesOut]));
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleConnectionStateChanged(ConnectionStateChangedAction action, IDispatcher dispatcher)
    {
        if (action.State != HubConnectionState.Connected)
            return Task.CompletedTask;

        var now = DateTime.UtcNow;
        if (now - _lastConnectedRefreshUtc < ConnectedRefreshThrottle)
            return Task.CompletedTask;

        _lastConnectedRefreshUtc = now;
        dispatcher.Dispatch(new LoadCurrentMetricsAction());
        dispatcher.Dispatch(new LoadMetricSeriesAction(
            [UiConstants.MetricKeyMessagesIn, UiConstants.MetricKeyMessagesOut]));
        return Task.CompletedTask;
    }
}
