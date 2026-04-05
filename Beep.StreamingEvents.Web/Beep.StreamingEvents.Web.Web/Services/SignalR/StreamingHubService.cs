using System.Collections.Concurrent;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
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
    private readonly HubConnection _connection;
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<StreamingHubService> _logger;
    private readonly ConcurrentDictionary<string, int> _groupRefCounts = new(StringComparer.Ordinal);

    public StreamingHubService(
        IConfiguration configuration,
        IDispatcher dispatcher,
        ILogger<StreamingHubService> logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;

        var hubUrl = configuration["Services:apiservice:https:0"]
                  ?? configuration["Services:apiservice:http:0"]
                  ?? "https+http://apiservice";

        // Trim trailing slash and append hub path.
        var baseUri = hubUrl.TrimEnd('/');
        var hubUri = $"{baseUri}/hubs/streaming";

        _connection = new HubConnectionBuilder()
            .WithUrl(hubUri)
            .WithAutomaticReconnect(new RetryPolicy())
            .Build();

        RegisterHandlers();
        RegisterLifecycleEvents();
    }

    public HubConnectionState State => _connection.State;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        if (_connection.State != HubConnectionState.Disconnected)
            return;

        _logger.LogInformation("Connecting to streaming hub...");
        await _connection.StartAsync(ct);
        _logger.LogInformation("Connected to streaming hub. State={State}", _connection.State);
    }

    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        if (_connection.State == HubConnectionState.Disconnected)
            return;

        _logger.LogInformation("Disconnecting from streaming hub...");
        await _connection.StopAsync(ct);
        _logger.LogInformation("Disconnected from streaming hub.");
    }

    // ── Group subscriptions ──────────────────────────────────────────────────

    public async Task SubscribeMetricsAsync(CancellationToken ct)
    {
        await EnsureConnectedAsync(ct);
        await _connection.InvokeAsync("JoinMetricsGroupAsync", ct);
    }

    public async Task UnsubscribeMetricsAsync(CancellationToken ct)
    {
        await _connection.InvokeAsync("LeaveMetricsGroupAsync", ct);
    }

    public async Task SubscribeNodeStatusAsync(CancellationToken ct)
    {
        await EnsureConnectedAsync(ct);
        await _connection.InvokeAsync("JoinNodeStatusGroupAsync", ct);
    }

    public async Task UnsubscribeNodeStatusAsync(CancellationToken ct)
    {
        await _connection.InvokeAsync("LeaveNodeStatusGroupAsync", ct);
    }

    public async Task SubscribeDlqAlertsAsync(CancellationToken ct)
    {
        await EnsureConnectedAsync(ct);
        await _connection.InvokeAsync("JoinDlqAlertsGroupAsync", ct);
    }

    public async Task UnsubscribeDlqAlertsAsync(CancellationToken ct)
    {
        await _connection.InvokeAsync("LeaveDlqAlertsGroupAsync", ct);
    }

    public async Task SubscribeSchemaAlertsAsync(CancellationToken ct)
    {
        await EnsureConnectedAsync(ct);
        await _connection.InvokeAsync("JoinSchemaAlertsGroupAsync", ct);
    }

    public async Task UnsubscribeSchemaAlertsAsync(CancellationToken ct)
    {
        await _connection.InvokeAsync("LeaveSchemaAlertsGroupAsync", ct);
    }

    public async Task SubscribeEventTailAsync(string topic, int partition, CancellationToken ct)
    {
        await EnsureConnectedAsync(ct);
        await _connection.InvokeAsync("JoinEventTailAsync", topic, partition, ct);
    }

    public async Task UnsubscribeEventTailAsync(string topic, int partition, CancellationToken ct)
    {
        await _connection.InvokeAsync("LeaveEventTailAsync", topic, partition, ct);
    }

    public async Task SubscribeMigrationAsync(string migrationId, CancellationToken ct)
    {
        await EnsureConnectedAsync(ct);
        await _connection.InvokeAsync("JoinMigrationGroupAsync", migrationId, ct);
    }

    public async Task UnsubscribeMigrationAsync(string migrationId, CancellationToken ct)
    {
        await _connection.InvokeAsync("LeaveMigrationGroupAsync", migrationId, ct);
    }

    // ── IAsyncDisposable ─────────────────────────────────────────────────────

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _connection.DisposeAsync();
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
            return Task.CompletedTask;
        };

        _connection.Reconnected += connectionId =>
        {
            _logger.LogInformation("SignalR reconnected. ConnectionId={ConnectionId}", connectionId);
            _dispatcher.Dispatch(new Store.SignalRConnection.ConnectionStateChangedAction(HubConnectionState.Connected));
            return Task.CompletedTask;
        };

        _connection.Closed += error =>
        {
            if (error is not null)
                _logger.LogError(error, "SignalR connection closed with error.");
            else
                _logger.LogInformation("SignalR connection closed.");

            _dispatcher.Dispatch(new Store.SignalRConnection.ConnectionStateChangedAction(HubConnectionState.Disconnected));
            return Task.CompletedTask;
        };
    }

    private async Task EnsureConnectedAsync(CancellationToken ct)
    {
        if (_connection.State == HubConnectionState.Disconnected)
            await ConnectAsync(ct);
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
