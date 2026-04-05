using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Metrics;

public sealed class MetricsEffects(IStreamingAdminClient client)
{
    [EffectMethod(typeof(LoadCurrentMetricsAction))]
    public async Task HandleLoad(IDispatcher dispatcher)
    {
        var result = await client.GetCurrentMetricsAsync();
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadCurrentMetricsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadCurrentMetricsFailedAction(result.ErrorMessage ?? "Failed to load metrics"));
    }

    [EffectMethod]
    public async Task HandleLoadSeries(LoadMetricSeriesAction action, IDispatcher dispatcher)
    {
        var result = await client.GetMetricSeriesAsync(action.MetricNames);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadMetricSeriesSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadMetricSeriesFailedAction(result.ErrorMessage ?? "Failed to load metric series"));
    }
}
