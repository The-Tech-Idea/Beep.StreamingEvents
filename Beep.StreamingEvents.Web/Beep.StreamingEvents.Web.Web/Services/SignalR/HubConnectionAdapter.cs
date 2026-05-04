using Microsoft.AspNetCore.SignalR.Client;

namespace Beep.StreamingEvents.Web.Web.Services.SignalR;

internal sealed class HubConnectionAdapter(HubConnection connection) : IStreamingHubConnection
{
    public HubConnectionState State => connection.State;

    public event Func<Exception?, Task>? Reconnecting
    {
        add => connection.Reconnecting += value;
        remove => connection.Reconnecting -= value;
    }

    public event Func<string?, Task>? Reconnected
    {
        add => connection.Reconnected += value;
        remove => connection.Reconnected -= value;
    }

    public event Func<Exception?, Task>? Closed
    {
        add => connection.Closed += value;
        remove => connection.Closed -= value;
    }

    public Task StartAsync(CancellationToken ct) => connection.StartAsync(ct);

    public Task StopAsync(CancellationToken ct) => connection.StopAsync(ct);

    public ValueTask DisposeAsync() => connection.DisposeAsync();

    public void On<T>(string methodName, Action<T> handler) => connection.On(methodName, handler);

    public Task InvokeAsync(string methodName, CancellationToken ct) => connection.InvokeAsync(methodName, ct);

    public Task InvokeAsync(string methodName, object? arg1, CancellationToken ct) => connection.InvokeAsync(methodName, arg1, ct);

    public Task InvokeAsync(string methodName, object? arg1, object? arg2, CancellationToken ct) => connection.InvokeAsync(methodName, arg1, arg2, ct);
}