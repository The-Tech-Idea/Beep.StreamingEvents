using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Observability;

public sealed class ObservabilityEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoadSnapshot(LoadObservabilitySnapshotAction action, IDispatcher dispatcher)
    {
        try
        {
            var metricsTask = client.GetCurrentMetricsAsync();
            var seriesTask = client.GetMetricSeriesAsync(
                ["messages_in_rate", "messages_out_rate", "consumer_lag"]);
            var capabilitiesTask = client.GetCapabilitiesAsync();
            var clusterTask = client.GetClusterSummaryAsync();

            await Task.WhenAll(metricsTask, seriesTask, capabilitiesTask, clusterTask).ConfigureAwait(false);

            var metrics = metricsTask.Result.Value ?? [];
            var series = seriesTask.Result.Value ?? [];
            var capabilities = capabilitiesTask.Result.Value ?? [];
            var nodes = clusterTask.Result.Value?.Nodes ?? Array.Empty<NodeSummaryDto>();

            dispatcher.Dispatch(new LoadObservabilitySnapshotSuccessAction(metrics, series, nodes, capabilities));
        }
        catch (Exception ex)
        {
            dispatcher.Dispatch(new LoadObservabilitySnapshotFailedAction(ex.Message));
        }
    }

    [EffectMethod(typeof(LoadAlertRulesAction))]
    public async Task HandleLoadAlerts(IDispatcher dispatcher)
    {
        var result = await client.GetAlertRulesAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadAlertRulesSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadAlertRulesFailedAction(result.ErrorMessage ?? "Failed to load alert rules"));
    }

    [EffectMethod]
    public async Task HandleCreateAlertRule(CreateAlertRuleAction action, IDispatcher dispatcher)
    {
        var result = await client.CreateAlertRuleAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new CreateAlertRuleSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new CreateAlertRuleFailedAction(result.ErrorMessage ?? "Failed to create alert rule"));
    }

    [EffectMethod]
    public async Task HandleToggleMute(ToggleAlertMuteAction action, IDispatcher dispatcher)
    {
        var result = await client.ToggleAlertMuteAsync(action.RuleId).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new ToggleAlertMuteSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new ToggleAlertMuteFailedAction(result.ErrorMessage ?? "Failed to toggle mute"));
    }
}
