using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.SignalRConnection;

public static class SignalRConnectionReducers
{
    [ReducerMethod]
    public static SignalRConnectionState OnStateChanged(SignalRConnectionState state, ConnectionStateChangedAction action) =>
        state with { ConnectionState = action.State };
}
