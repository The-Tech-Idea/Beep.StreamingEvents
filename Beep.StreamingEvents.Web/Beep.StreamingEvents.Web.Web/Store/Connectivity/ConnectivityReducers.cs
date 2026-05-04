using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Connectivity;

public static class ConnectivityReducers
{
    [ReducerMethod(typeof(StartHubAction))]
    public static ConnectivityState OnStartHub(ConnectivityState state) =>
        state with { IsBusy = true };

    [ReducerMethod(typeof(StopHubAction))]
    public static ConnectivityState OnStopHub(ConnectivityState state) =>
        state with { IsBusy = true };

    [ReducerMethod(typeof(ReconnectHubAction))]
    public static ConnectivityState OnReconnectHub(ConnectivityState state) =>
        state with { IsBusy = true };

    [ReducerMethod(typeof(SuspendHubAction))]
    public static ConnectivityState OnSuspendHub(ConnectivityState state) =>
        state with { IsBusy = true };

    [ReducerMethod(typeof(ResumeHubAction))]
    public static ConnectivityState OnResumeHub(ConnectivityState state) =>
        state with { IsBusy = true };

    [ReducerMethod(typeof(HubConnectingAction))]
    public static ConnectivityState OnConnecting(ConnectivityState state) =>
        state with { HubStatus = ServiceState.Starting, IsBusy = true, HubErrorMessage = null };

    [ReducerMethod(typeof(HubConnectedAction))]
    public static ConnectivityState OnConnected(ConnectivityState state) =>
        state with { HubStatus = ServiceState.Running, IsBusy = false, HubErrorMessage = null };

    [ReducerMethod(typeof(HubSuspendedAction))]
    public static ConnectivityState OnSuspended(ConnectivityState state) =>
        state with { HubStatus = ServiceState.Suspended, IsBusy = false };

    [ReducerMethod(typeof(HubDisconnectedAction))]
    public static ConnectivityState OnDisconnected(ConnectivityState state) =>
        state with { HubStatus = ServiceState.Stopped, IsBusy = false };

    [ReducerMethod]
    public static ConnectivityState OnFailed(ConnectivityState state, HubConnectionFailedAction action) =>
        state with { HubStatus = ServiceState.Error, IsBusy = false, HubErrorMessage = action.Message };

    [ReducerMethod]
    public static ConnectivityState OnSetPolling(ConnectivityState state, SetPollingEnabledAction action) =>
        state with { PollingEnabled = action.Enabled, PollingStatus = action.Enabled ? ServiceState.Running : ServiceState.Stopped };

    [ReducerMethod(typeof(SuspendPollingAction))]
    public static ConnectivityState OnSuspendPolling(ConnectivityState state) =>
        state with { PollingStatus = ServiceState.Suspended };

    [ReducerMethod(typeof(ResumePollingAction))]
    public static ConnectivityState OnResumePolling(ConnectivityState state) =>
        state with { PollingStatus = ServiceState.Running };
}
