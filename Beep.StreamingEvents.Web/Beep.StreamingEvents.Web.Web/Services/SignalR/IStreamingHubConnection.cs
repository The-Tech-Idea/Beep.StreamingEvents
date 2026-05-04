using Microsoft.AspNetCore.SignalR.Client;

namespace Beep.StreamingEvents.Web.Web.Services.SignalR;

internal interface IStreamingHubConnection : IAsyncDisposable
{
    HubConnectionState State { get; }

    event Func<Exception?, Task>? Reconnecting;
    event Func<string?, Task>? Reconnected;
    event Func<Exception?, Task>? Closed;

    Task StartAsync(CancellationToken ct);
    Task StopAsync(CancellationToken ct);

    void On<T>(string methodName, Action<T> handler);

    Task InvokeAsync(string methodName, CancellationToken ct);
    Task InvokeAsync(string methodName, object? arg1, CancellationToken ct);
    Task InvokeAsync(string methodName, object? arg1, object? arg2, CancellationToken ct);
}