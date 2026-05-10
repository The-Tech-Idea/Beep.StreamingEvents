using Microsoft.AspNetCore.SignalR;
using Beep.StreamingEvents.Web.Contracts.Hubs;

namespace Beep.StreamingEvents.Web.ApiService.Hubs;

/// <summary>
/// Typed SignalR hub. Clients implement <see cref="IStreamingHubClient"/>.
/// Group management is in <c>StreamingHub.Groups.cs</c>.
/// Broadcasters push to groups via <see cref="IHubContext{StreamingHub, IStreamingHubClient}"/>.
/// </summary>
public sealed partial class StreamingHub : Hub<IStreamingHubClient>
{
    private readonly IEventTailTracker _eventTailTracker;

    public StreamingHub(IEventTailTracker eventTailTracker)
    {
        _eventTailTracker = eventTailTracker;
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // Framework removes the connection from all groups automatically on disconnect.
        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }
}
