using Beep.StreamingEvents.Web.Web.Store.SignalRConnection;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class SignalRStatusBadge : FluxorComponent
{
    [Inject] private IState<SignalRConnectionState> ConnectionState { get; set; } = default!;

    private HubConnectionState State => ConnectionState.Value.ConnectionState;

    private string Label => State switch
    {
        HubConnectionState.Connected    => "Live",
        HubConnectionState.Reconnecting => "Reconnecting",
        HubConnectionState.Disconnected => "Offline",
        _                               => "Unknown"
    };

    private Color ChipColor => State switch
    {
        HubConnectionState.Connected    => Color.Success,
        HubConnectionState.Reconnecting => Color.Warning,
        HubConnectionState.Disconnected => Color.Error,
        _                               => Color.Default
    };

    private string ChipIcon => State switch
    {
        HubConnectionState.Connected    => Icons.Material.Filled.Wifi,
        HubConnectionState.Reconnecting => Icons.Material.Filled.Sync,
        HubConnectionState.Disconnected => Icons.Material.Filled.WifiOff,
        _                               => Icons.Material.Filled.HelpOutline
    };

    private string TooltipText => State switch
    {
        HubConnectionState.Connected    => "Real-time connection is active",
        HubConnectionState.Reconnecting => "Attempting to reconnect...",
        HubConnectionState.Disconnected => "Real-time connection lost",
        _                               => "Connection state unknown"
    };
}
