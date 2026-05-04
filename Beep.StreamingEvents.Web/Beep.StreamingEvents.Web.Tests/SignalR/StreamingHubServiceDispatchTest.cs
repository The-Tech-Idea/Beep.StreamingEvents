using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Beep.StreamingEvents.Web.Web.Services.SignalR;
using Beep.StreamingEvents.Web.Web.Store.Cluster;
using Beep.StreamingEvents.Web.Web.Store.Metrics;
using Beep.StreamingEvents.Web.Web.Store.Observability;
using Beep.StreamingEvents.Web.Web.Store.SignalRConnection;
using Fluxor;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging.Abstractions;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.SignalR;

public sealed class StreamingHubServiceDispatchTest
{
    [Fact]
    public void MetricsUpdatedAsync_DispatchesObservabilityAndMetricsActions()
    {
        var connection = new FakeStreamingHubConnection();
        var dispatcher = new CapturingDispatcher();
        _ = new StreamingHubService(connection, dispatcher, NullLogger<StreamingHubService>.Instance);

        var snapshot = new MetricsSnapshotViewModel
        {
            Metrics =
            [
                new StreamMetricDto
                {
                    Name = "orders.published",
                    Value = 12,
                    Unit = "messages",
                    Timestamp = DateTimeOffset.UtcNow,
                    Labels = new Dictionary<string, string> { ["topic"] = "orders" }
                }
            ]
        };

        connection.Raise("MetricsUpdatedAsync", snapshot);

        var actions = dispatcher.Actions;
        Assert.Collection(actions,
            action =>
            {
                var pushUpdate = Assert.IsType<PushMetricsUpdateAction>(action);
                Assert.Single(pushUpdate.Metrics);
            },
            action =>
            {
                var pushSnapshot = Assert.IsType<PushMetricsSnapshotAction>(action);
                Assert.Single(pushSnapshot.Metrics);
            });
    }

    [Fact]
    public void NodeStatusChangedAsync_DispatchesClusterPushAction()
    {
        var connection = new FakeStreamingHubConnection();
        var dispatcher = new CapturingDispatcher();
        _ = new StreamingHubService(connection, dispatcher, NullLogger<StreamingHubService>.Instance);

        var status = new NodeStatusViewModel
        {
            NodeId = "node-1",
            Role = "Broker",
            IsHealthy = true,
            PartitionCount = 4,
            At = DateTimeOffset.UtcNow,
        };

        connection.Raise("NodeStatusChangedAsync", status);

        var action = Assert.Single(dispatcher.Actions);
        var pushStatus = Assert.IsType<PushNodeStatusAction>(action);
        Assert.Equal("node-1", pushStatus.Status.NodeId);
        Assert.True(pushStatus.Status.IsHealthy);
    }

    [Fact]
    public async Task Reconnected_DispatchesConnectedState()
    {
        var connection = new FakeStreamingHubConnection();
        var dispatcher = new CapturingDispatcher();
        _ = new StreamingHubService(connection, dispatcher, NullLogger<StreamingHubService>.Instance);

        await connection.TriggerReconnectedAsync("connection-1");

        var action = Assert.Single(dispatcher.Actions);
        var stateChange = Assert.IsType<ConnectionStateChangedAction>(action);
        Assert.Equal(HubConnectionState.Connected, stateChange.State);
    }

    private sealed class CapturingDispatcher : IDispatcher
    {
        public List<object> Actions { get; } = new();

        public event EventHandler<ActionDispatchedEventArgs>? ActionDispatched;

        public void Dispatch(object action)
        {
            Actions.Add(action);
        }
    }

    private sealed class FakeStreamingHubConnection : IStreamingHubConnection
    {
        private readonly Dictionary<string, Delegate> _handlers = new(StringComparer.Ordinal);

        public HubConnectionState State { get; private set; } = HubConnectionState.Disconnected;

        public event Func<Exception?, Task>? Reconnecting;
        public event Func<string?, Task>? Reconnected;
        public event Func<Exception?, Task>? Closed;

        public Task StartAsync(CancellationToken ct)
        {
            State = HubConnectionState.Connected;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken ct)
        {
            State = HubConnectionState.Disconnected;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public void On<T>(string methodName, Action<T> handler) => _handlers[methodName] = handler;

        public Task InvokeAsync(string methodName, CancellationToken ct) => Task.CompletedTask;

        public Task InvokeAsync(string methodName, object? arg1, CancellationToken ct) => Task.CompletedTask;

        public Task InvokeAsync(string methodName, object? arg1, object? arg2, CancellationToken ct) => Task.CompletedTask;

        public void Raise<T>(string methodName, T payload)
        {
            var handler = Assert.IsType<Action<T>>(_handlers[methodName]);
            handler(payload);
        }

        public Task TriggerReconnectedAsync(string? connectionId)
        {
            State = HubConnectionState.Connected;
            return Reconnected?.Invoke(connectionId) ?? Task.CompletedTask;
        }
    }
}