using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;
using Microsoft.AspNetCore.SignalR.Client;

namespace Beep.StreamingEvents.Web.Web.Services.SignalR;

/// <summary>
/// Client-side SignalR connection manager. Connects to <c>/hubs/streaming</c>,
/// registers typed <c>.On&lt;T&gt;</c> handlers that dispatch Fluxor actions,
/// and exposes subscribe/unsubscribe methods for hub groups.
/// </summary>
public sealed class StreamingHubService : IStreamingHubService
{
    private readonly IStreamingHubConnection _connection;
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<StreamingHubService> _logger;
    private readonly object _subscriptionSync = new();
    private readonly Dictionary<string, GroupSubscription> _subscriptions = new(StringComparer.Ordinal);

    // ── IControllableService ──────────────────────────────────────────────
    public ServiceState State { get; private set; } = ServiceState.Stopped;
    public string? ErrorMessage { get; private set; }
    public event EventHandler<ServiceState>? StateChanged;

    private void SetState(ServiceState next, string? error = null)
    {
        State = next;
        ErrorMessage = error;
        StateChanged?.Invoke(this, next);
    }

    public StreamingHubService(
        IConfiguration configuration,
        IHttpMessageHandlerFactory handlerFactory,
        IDispatcher dispatcher,
        ILogger<StreamingHubService> logger)
        : this(CreateConnection(configuration, handlerFactory), dispatcher, logger)
    {
    }

    internal StreamingHubService(
        IStreamingHubConnection connection,
        IDispatcher dispatcher,
        ILogger<StreamingHubService> logger)
    {
        _connection = connection;
        _dispatcher = dispatcher;
        _logger = logger;

        RegisterHandlers();
        RegisterLifecycleEvents();
    }

    public HubConnectionState ConnectionState => _connection.State;

    // ── IControllableService lifecycle ───────────────────────────────────

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (State is ServiceState.Running or ServiceState.Starting)
            return;

        SetState(ServiceState.Starting);
        try
        {
            await ConnectAsync(ct).ConfigureAwait(false);
            SetState(ServiceState.Running);
        }
        catch (Exception ex)
        {
            SetState(ServiceState.Error, ex.Message);
            throw;
        }
    }

    public async Task SuspendAsync(CancellationToken ct = default)
    {
        if (State is not ServiceState.Running)
            return;

        // Leave all active hub groups but keep the connection alive.
        await LeaveAllGroupsAsync(ct).ConfigureAwait(false);
        SetState(ServiceState.Suspended);
    }

    public async Task ResumeAsync(CancellationToken ct = default)
    {
        if (State is not ServiceState.Suspended)
            return;

        if (_connection.State == HubConnectionState.Disconnected)
            await ConnectAsync(ct).ConfigureAwait(false);

        await RejoinGroupsAsync().ConfigureAwait(false);
        SetState(ServiceState.Running);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (State is ServiceState.Stopped or ServiceState.Stopping)
            return;

        SetState(ServiceState.Stopping);
        try
        {
            await DisconnectAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            SetState(ServiceState.Stopped);
        }
    }

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        if (_connection.State != HubConnectionState.Disconnected)
            return;

        _logger.LogInformation("Connecting to streaming hub...");
        await _connection.StartAsync(ct).ConfigureAwait(false);
        _dispatcher.Dispatch(new Store.SignalRConnection.ConnectionStateChangedAction(HubConnectionState.Connected));
        _logger.LogInformation("Connected to streaming hub. State={State}", _connection.State);
    }

    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        if (_connection.State == HubConnectionState.Disconnected)
            return;

        _logger.LogInformation("Disconnecting from streaming hub...");
        await _connection.StopAsync(ct).ConfigureAwait(false);
        _dispatcher.Dispatch(new Store.SignalRConnection.ConnectionStateChangedAction(HubConnectionState.Disconnected));
        _logger.LogInformation("Disconnected from streaming hub.");
    }

    // ── Group subscriptions ──────────────────────────────────────────────────

    public Task SubscribeMetricsAsync(CancellationToken ct)
        => SubscribeAsync(
            key: "metrics",
            joinAsync: static (connection, token) => connection.InvokeAsync("JoinMetricsGroupAsync", token),
            leaveAsync: static (connection, token) => connection.InvokeAsync("LeaveMetricsGroupAsync", token),
            ct);

    public Task UnsubscribeMetricsAsync(CancellationToken ct)
        => UnsubscribeAsync("metrics", ct);

    public Task SubscribeNodeStatusAsync(CancellationToken ct)
        => SubscribeAsync(
            key: "node-status",
            joinAsync: static (connection, token) => connection.InvokeAsync("JoinNodeStatusGroupAsync", token),
            leaveAsync: static (connection, token) => connection.InvokeAsync("LeaveNodeStatusGroupAsync", token),
            ct);

    public Task UnsubscribeNodeStatusAsync(CancellationToken ct)
        => UnsubscribeAsync("node-status", ct);

    public Task SubscribeDlqAlertsAsync(CancellationToken ct)
        => SubscribeAsync(
            key: "dlq-alerts",
            joinAsync: static (connection, token) => connection.InvokeAsync("JoinDlqAlertsGroupAsync", token),
            leaveAsync: static (connection, token) => connection.InvokeAsync("LeaveDlqAlertsGroupAsync", token),
            ct);

    public Task UnsubscribeDlqAlertsAsync(CancellationToken ct)
        => UnsubscribeAsync("dlq-alerts", ct);

    public Task SubscribeSchemaAlertsAsync(CancellationToken ct)
        => SubscribeAsync(
            key: "schema-alerts",
            joinAsync: static (connection, token) => connection.InvokeAsync("JoinSchemaAlertsGroupAsync", token),
            leaveAsync: static (connection, token) => connection.InvokeAsync("LeaveSchemaAlertsGroupAsync", token),
            ct);

    public Task UnsubscribeSchemaAlertsAsync(CancellationToken ct)
        => UnsubscribeAsync("schema-alerts", ct);

    public Task SubscribeEventTailAsync(string topic, int partition, CancellationToken ct)
        => SubscribeAsync(
            key: BuildEventTailKey(topic, partition),
            joinAsync: (connection, token) => connection.InvokeAsync("JoinEventTailAsync", topic, partition, token),
            leaveAsync: (connection, token) => connection.InvokeAsync("LeaveEventTailAsync", topic, partition, token),
            ct);

    public Task UnsubscribeEventTailAsync(string topic, int partition, CancellationToken ct)
        => UnsubscribeAsync(BuildEventTailKey(topic, partition), ct);

    public Task SubscribeMigrationAsync(string migrationId, CancellationToken ct)
        => SubscribeAsync(
            key: BuildMigrationKey(migrationId),
            joinAsync: (connection, token) => connection.InvokeAsync("JoinMigrationGroupAsync", migrationId, token),
            leaveAsync: (connection, token) => connection.InvokeAsync("LeaveMigrationGroupAsync", migrationId, token),
            ct);

    public Task UnsubscribeMigrationAsync(string migrationId, CancellationToken ct)
        => UnsubscribeAsync(BuildMigrationKey(migrationId), ct);

    // ── IAsyncDisposable ─────────────────────────────────────────────────────

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error disposing SignalR hub connection.");
        }
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    private void RegisterHandlers()
    {
        _connection.On<MetricsSnapshotViewModel>("MetricsUpdatedAsync", snapshot =>
        {
            _dispatcher.Dispatch(new Store.Observability.PushMetricsUpdateAction(snapshot.Metrics));
            _dispatcher.Dispatch(new Store.Metrics.PushMetricsSnapshotAction(snapshot.Metrics));
        });

        _connection.On<NodeStatusViewModel>("NodeStatusChangedAsync", status =>
        {
            _dispatcher.Dispatch(new Store.Cluster.PushNodeStatusAction(status));
        });

        _connection.On<DlqAlertViewModel>("DlqAlertFiredAsync", alert =>
        {
            _dispatcher.Dispatch(new Store.Reliability.PushDlqAlertAction(alert));
        });

        _connection.On<SchemaCompatAlertViewModel>("SchemaCompatAlertAsync", alert =>
        {
            _dispatcher.Dispatch(new Store.Schema.PushSchemaCompatAlertAction(alert));
        });

        _connection.On<EventTailEntryViewModel>("EventReceivedAsync", entry =>
        {
            _dispatcher.Dispatch(new Store.EventTail.PushEventTailEntryAction(entry));
        });

        _connection.On<MigrationProgressViewModel>("MigrationProgressAsync", progress =>
        {
            _dispatcher.Dispatch(new Store.Storage.PushMigrationProgressAction(progress));
        });

        _connection.On<ConsumerLagUpdateViewModel>("ConsumerLagUpdatedAsync", update =>
        {
            _dispatcher.Dispatch(new Store.Consumers.PushConsumerLagUpdateAction(update));
        });
    }

    private void RegisterLifecycleEvents()
    {
        _connection.Reconnecting += error =>
        {
            _logger.LogWarning(error, "SignalR reconnecting...");
            _dispatcher.Dispatch(new Store.SignalRConnection.ConnectionStateChangedAction(HubConnectionState.Reconnecting));
            SetState(ServiceState.Starting);
            return Task.CompletedTask;
        };

        _connection.Reconnected += async connectionId =>
        {
            _logger.LogInformation("SignalR reconnected. ConnectionId={ConnectionId}. Re-joining groups...", connectionId);
            _dispatcher.Dispatch(new Store.SignalRConnection.ConnectionStateChangedAction(HubConnectionState.Connected));
            await RejoinGroupsAsync().ConfigureAwait(false);
            SetState(ServiceState.Running);
        };

        _connection.Closed += error =>
        {
            if (error is not null)
            {
                _logger.LogError(error, "SignalR connection closed with error.");
                SetState(ServiceState.Error, error.Message);
            }
            else
            {
                _logger.LogInformation("SignalR connection closed.");
                if (State is not ServiceState.Stopped and not ServiceState.Stopping)
                    SetState(ServiceState.Stopped);
            }

            _dispatcher.Dispatch(new Store.SignalRConnection.ConnectionStateChangedAction(HubConnectionState.Disconnected));
            return Task.CompletedTask;
        };
    }

    private async Task LeaveAllGroupsAsync(CancellationToken ct)
    {
        KeyValuePair<string, GroupSubscription>[] activeSubscriptions;
        lock (_subscriptionSync)
        {
            activeSubscriptions = _subscriptions
                .Where(entry => entry.Value.RefCount > 0)
                .ToArray();
        }

        foreach (var sub in activeSubscriptions)
        {
            try
            {
                await sub.Value.LeaveAsync(_connection, ct).ConfigureAwait(false);
                _logger.LogDebug("Left group (suspend): {Group}", sub.Key);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to leave group on suspend: {Group}", sub.Key);
            }
        }
    }

    private async Task RejoinGroupsAsync()
    {
        KeyValuePair<string, GroupSubscription>[] activeSubscriptions;
        lock (_subscriptionSync)
        {
            activeSubscriptions = _subscriptions
                .Where(entry => entry.Value.RefCount > 0)
                .ToArray();
        }

        foreach (var subscription in activeSubscriptions)
        {
            try
            {
                await subscription.Value.JoinAsync(_connection, CancellationToken.None).ConfigureAwait(false);
                _logger.LogDebug("Re-joined group: {Group}", subscription.Key);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to re-join group: {Group}", subscription.Key);
            }
        }
    }

    private async Task SubscribeAsync(
        string key,
        Func<IStreamingHubConnection, CancellationToken, Task> joinAsync,
        Func<IStreamingHubConnection, CancellationToken, Task> leaveAsync,
        CancellationToken ct)
    {
        await EnsureConnectedAsync(ct).ConfigureAwait(false);

        var shouldJoin = false;
        lock (_subscriptionSync)
        {
            if (_subscriptions.TryGetValue(key, out var existing))
            {
                existing.RefCount++;
                return;
            }

            _subscriptions[key] = new GroupSubscription(joinAsync, leaveAsync);
            shouldJoin = true;
        }

        if (!shouldJoin)
            return;

        await joinAsync(_connection, ct).ConfigureAwait(false);
        _logger.LogDebug("Subscribed to group: {Group}", key);
    }

    private async Task UnsubscribeAsync(string key, CancellationToken ct)
    {
        Func<IStreamingHubConnection, CancellationToken, Task>? leaveAsync = null;
        lock (_subscriptionSync)
        {
            if (!_subscriptions.TryGetValue(key, out var existing))
                return;

            existing.RefCount--;
            if (existing.RefCount <= 0)
            {
                _subscriptions.Remove(key);
                leaveAsync = existing.LeaveAsync;
            }
        }

        if (leaveAsync is null || _connection.State == HubConnectionState.Disconnected)
            return;

        await leaveAsync(_connection, ct).ConfigureAwait(false);
        _logger.LogDebug("Unsubscribed from group: {Group}", key);
    }

    private async Task EnsureConnectedAsync(CancellationToken ct)
    {
        if (_connection.State == HubConnectionState.Disconnected)
            await ConnectAsync(ct).ConfigureAwait(false);
    }

    private static string BuildEventTailKey(string topic, int partition)
        => $"event-tail:{topic}:{partition}";

    private static string BuildMigrationKey(string migrationId)
        => $"migration:{migrationId}";

    private sealed class GroupSubscription(
        Func<IStreamingHubConnection, CancellationToken, Task> joinAsync,
        Func<IStreamingHubConnection, CancellationToken, Task> leaveAsync)
    {
        public int RefCount { get; set; } = 1;
        public Func<IStreamingHubConnection, CancellationToken, Task> JoinAsync { get; } = joinAsync;
        public Func<IStreamingHubConnection, CancellationToken, Task> LeaveAsync { get; } = leaveAsync;
    }

    private static IStreamingHubConnection CreateConnection(IConfiguration configuration, IHttpMessageHandlerFactory handlerFactory)
    {
        // Prefer the Aspire-injected concrete endpoints; fall back to the service-discovery
        // scheme so that Aspire's delegating handler can resolve it at request time.
        // Using IHttpMessageHandlerFactory ensures SocketsHttpHandler never sees the
        // 'https+http' scheme directly (the service-discovery layer rewrites it first).
        var hubUrl = configuration["Services:apiservice:https:0"]
                  ?? configuration["Services:apiservice:http:0"]
                  ?? "https+http://apiservice";

        var baseUri = hubUrl.TrimEnd('/');
        var hubUri = $"{baseUri}/hubs/streaming";

        var connection = new HubConnectionBuilder()
            .WithUrl(hubUri, options =>
            {
                options.HttpMessageHandlerFactory = _ => handlerFactory.CreateHandler("signalr-hub");
            })
            .WithAutomaticReconnect(new RetryPolicy())
            .Build();

        return new HubConnectionAdapter(connection);
    }

    /// <summary>Exponential backoff retry: 0s, 2s, 5s, 10s, 30s then every 30s.</summary>
    private sealed class RetryPolicy : IRetryPolicy
    {
        private static readonly TimeSpan[] _delays =
        [
            TimeSpan.Zero,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(30),
        ];

        public TimeSpan? NextRetryDelay(RetryContext retryContext)
        {
            var index = (int)Math.Min(retryContext.PreviousRetryCount, _delays.Length - 1);
            return _delays[index];
        }
    }
}
