using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Contracts.Hubs;

/// <summary>
/// Typed client interface pushed by the server to connected Blazor clients.
/// All methods are fire-and-forget from the server's perspective.
/// </summary>
public interface IStreamingHubClient
{
    Task MetricsUpdatedAsync(MetricsSnapshotViewModel snapshot, CancellationToken ct);
    Task EventReceivedAsync(EventTailEntryViewModel entry, CancellationToken ct);
    Task NodeStatusChangedAsync(NodeStatusViewModel status, CancellationToken ct);
    Task MigrationProgressAsync(MigrationProgressViewModel progress, CancellationToken ct);
    Task DlqAlertFiredAsync(DlqAlertViewModel alert, CancellationToken ct);
    Task SchemaCompatAlertAsync(SchemaCompatAlertViewModel alert, CancellationToken ct);
    Task ConsumerLagUpdatedAsync(ConsumerLagUpdateViewModel update, CancellationToken ct);
}
