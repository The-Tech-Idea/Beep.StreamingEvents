using Beep.StreamingEvents.Web.Contracts.Hubs;

namespace Beep.StreamingEvents.Web.ApiService.Hubs;

public sealed partial class StreamingHub
{
    // ── static groups ────────────────────────────────────────────────────────

    public Task JoinMetricsGroupAsync(CancellationToken ct = default)
        => Groups.AddToGroupAsync(Context.ConnectionId, HubGroupNames.Metrics, ct);

    public Task LeaveMetricsGroupAsync(CancellationToken ct = default)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, HubGroupNames.Metrics, ct);

    public Task JoinNodeStatusGroupAsync(CancellationToken ct = default)
        => Groups.AddToGroupAsync(Context.ConnectionId, HubGroupNames.NodeStatus, ct);

    public Task LeaveNodeStatusGroupAsync(CancellationToken ct = default)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, HubGroupNames.NodeStatus, ct);

    public Task JoinDlqAlertsGroupAsync(CancellationToken ct = default)
        => Groups.AddToGroupAsync(Context.ConnectionId, HubGroupNames.DlqAlerts, ct);

    public Task LeaveDlqAlertsGroupAsync(CancellationToken ct = default)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, HubGroupNames.DlqAlerts, ct);

    public Task JoinSchemaAlertsGroupAsync(CancellationToken ct = default)
        => Groups.AddToGroupAsync(Context.ConnectionId, HubGroupNames.SchemaAlerts, ct);

    public Task LeaveSchemaAlertsGroupAsync(CancellationToken ct = default)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, HubGroupNames.SchemaAlerts, ct);

    // ── dynamic groups ───────────────────────────────────────────────────────

    public async Task JoinEventTailAsync(string topic, int partition, CancellationToken ct = default)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, HubGroupNames.EventTail(topic, partition), ct).ConfigureAwait(false);
        _eventTailTracker.Subscribe(topic, partition);
    }

    public async Task LeaveEventTailAsync(string topic, int partition, CancellationToken ct = default)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, HubGroupNames.EventTail(topic, partition), ct).ConfigureAwait(false);
        _eventTailTracker.Unsubscribe(topic, partition);
    }

    public Task JoinMigrationGroupAsync(string migrationId, CancellationToken ct = default)
        => Groups.AddToGroupAsync(Context.ConnectionId, HubGroupNames.Migration(migrationId), ct);

    public Task LeaveMigrationGroupAsync(string migrationId, CancellationToken ct = default)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, HubGroupNames.Migration(migrationId), ct);

    // ── generic leave ────────────────────────────────────────────────────────

    public Task LeaveGroupAsync(string groupName, CancellationToken ct = default)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName, ct);
}
