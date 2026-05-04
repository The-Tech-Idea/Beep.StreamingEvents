using Beep.StreamingEvents.Web.Web.Services;
using Beep.StreamingEvents.Web.Web.Services.SignalR;
using Fluxor;
using Microsoft.Extensions.Logging;

namespace Beep.StreamingEvents.Web.Web.Store.Connectivity;

/// <summary>
/// Fluxor effects that bridge admin commands (Start/Suspend/Resume/Stop/Reconnect)
/// to the circuit-scoped <see cref="IStreamingHubService"/>.
/// </summary>
public sealed class ConnectivityEffects(
    IStreamingHubService hubService,
    ILogger<ConnectivityEffects> logger)
{
    [EffectMethod(typeof(StartHubAction))]
    public async Task HandleStartHub(IDispatcher dispatcher)
    {
        dispatcher.Dispatch(new HubConnectingAction());
        try
        {
            await hubService.StartAsync();
            await hubService.SubscribeMetricsAsync();
            await hubService.SubscribeNodeStatusAsync();
            await hubService.SubscribeDlqAlertsAsync();
            await hubService.SubscribeSchemaAlertsAsync();
            dispatcher.Dispatch(new HubConnectedAction());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Hub connection failed");
            dispatcher.Dispatch(new HubConnectionFailedAction(ex.Message));
        }
    }

    [EffectMethod(typeof(StopHubAction))]
    public async Task HandleStopHub(IDispatcher dispatcher)
    {
        try
        {
            await hubService.StopAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Hub disconnect error");
        }
        dispatcher.Dispatch(new HubDisconnectedAction());
    }

    [EffectMethod(typeof(ReconnectHubAction))]
    public async Task HandleReconnectHub(IDispatcher dispatcher)
    {
        dispatcher.Dispatch(new HubConnectingAction());
        try
        {
            await hubService.StopAsync();
            await hubService.StartAsync();
            await hubService.SubscribeMetricsAsync();
            await hubService.SubscribeNodeStatusAsync();
            await hubService.SubscribeDlqAlertsAsync();
            await hubService.SubscribeSchemaAlertsAsync();
            dispatcher.Dispatch(new HubConnectedAction());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Hub reconnect failed");
            dispatcher.Dispatch(new HubConnectionFailedAction(ex.Message));
        }
    }

    [EffectMethod(typeof(SuspendHubAction))]
    public async Task HandleSuspendHub(IDispatcher dispatcher)
    {
        try
        {
            await hubService.SuspendAsync();
            dispatcher.Dispatch(new HubSuspendedAction());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Hub suspend error");
        }
    }

    [EffectMethod(typeof(ResumeHubAction))]
    public async Task HandleResumeHub(IDispatcher dispatcher)
    {
        try
        {
            await hubService.ResumeAsync();
            dispatcher.Dispatch(new HubConnectedAction());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Hub resume error");
            dispatcher.Dispatch(new HubConnectionFailedAction(ex.Message));
        }
    }
}
