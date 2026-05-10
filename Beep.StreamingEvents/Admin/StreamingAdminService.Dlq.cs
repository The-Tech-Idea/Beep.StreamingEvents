using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public Task<OperationResult<PagedResult<DlqEntryDto>>> GetDlqEntriesAsync(
        string dlqTopic, PaginationRequest pagination, CancellationToken ct = default)
        => _messageService.GetDlqEntriesAsync(dlqTopic, pagination, ct);

    public Task<OperationResult<bool>> ReplayDlqEntryAsync(
        string dlqTopic, string entryId, CancellationToken ct = default)
        => _messageService.ReplayDlqEntryAsync(dlqTopic, entryId, ct);

    public Task<OperationResult<int>> PurgeDlqAsync(
        string dlqTopic, CancellationToken ct = default)
        => _messageService.PurgeDlqAsync(dlqTopic, ct);
}