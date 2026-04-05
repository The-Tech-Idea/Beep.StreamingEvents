using Fluxor;
using Microsoft.AspNetCore.SignalR.Client;

namespace Beep.StreamingEvents.Web.Web.Store.SignalRConnection;

[FeatureState]
public sealed record SignalRConnectionState
{
    public HubConnectionState ConnectionState { get; init; } = HubConnectionState.Disconnected;
}
