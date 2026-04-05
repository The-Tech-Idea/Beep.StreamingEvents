using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Messaging;

/// <summary>
/// Internal seam that owns message inspection/produce, DLQ, and outbox admin operations.
/// Extracted from <see cref="StreamingAdminService"/> so the root constructor no longer
/// needs direct dependencies on <see cref="IDlqReprocessor"/> or <see cref="IOutboxStore"/>.
/// </summary>
public interface IStreamingAdminMessageService
{
    // ── Messages ──────────────────────────────────────────────────────────

    Task<OperationResult<IReadOnlyList<MessageDto>>> GetMessagesAsync(
        string topic, MessageFilterViewModel filter, CancellationToken ct = default);

    Task<OperationResult<bool>> ProduceMessageAsync(
        ProduceMessageViewModel vm, CancellationToken ct = default);

    // ── DLQ ───────────────────────────────────────────────────────────────

    Task<OperationResult<PagedResult<DlqEntryDto>>> GetDlqEntriesAsync(
        string dlqTopic, PaginationRequest pagination, CancellationToken ct = default);

    Task<OperationResult<bool>> ReplayDlqEntryAsync(
        string dlqTopic, string entryId, CancellationToken ct = default);

    Task<OperationResult<int>> PurgeDlqAsync(
        string dlqTopic, CancellationToken ct = default);

    // ── Outbox ────────────────────────────────────────────────────────────

    Task<OperationResult<PagedResult<OutboxEntryDto>>> GetOutboxEntriesAsync(
        PaginationRequest pagination, CancellationToken ct = default);
}
