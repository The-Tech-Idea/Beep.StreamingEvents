using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Microsoft.AspNetCore.SignalR.Client;

namespace Beep.StreamingEvents.Web.Web.Services.SignalR;

/// <summary>
/// Manages the SignalR connection to <c>/hubs/streaming</c> and exposes methods
/// for subscribing/unsubscribing to server push groups.
/// </summary>
public interface IStreamingHubService : IAsyncDisposable
{
    /// <summary>Current connection state.</summary>
    HubConnectionState State { get; }

    /// <summary>Opens the SignalR connection with auto-reconnect.</summary>
    Task ConnectAsync(CancellationToken ct = default);

    /// <summary>Gracefully closes the connection.</summary>
    Task DisconnectAsync(CancellationToken ct = default);

    // ── Group subscriptions ──────────────────────────────────────────────────

    Task SubscribeMetricsAsync(CancellationToken ct = default);
    Task UnsubscribeMetricsAsync(CancellationToken ct = default);

    Task SubscribeNodeStatusAsync(CancellationToken ct = default);
    Task UnsubscribeNodeStatusAsync(CancellationToken ct = default);

    Task SubscribeDlqAlertsAsync(CancellationToken ct = default);
    Task UnsubscribeDlqAlertsAsync(CancellationToken ct = default);

    Task SubscribeSchemaAlertsAsync(CancellationToken ct = default);
    Task UnsubscribeSchemaAlertsAsync(CancellationToken ct = default);

    Task SubscribeEventTailAsync(string topic, int partition, CancellationToken ct = default);
    Task UnsubscribeEventTailAsync(string topic, int partition, CancellationToken ct = default);

    Task SubscribeMigrationAsync(string migrationId, CancellationToken ct = default);
    Task UnsubscribeMigrationAsync(string migrationId, CancellationToken ct = default);
}
