using Microsoft.AspNetCore.SignalR.Client;

namespace Beep.StreamingEvents.Web.Web.Store.SignalRConnection;

public sealed record ConnectionStateChangedAction(HubConnectionState State);
