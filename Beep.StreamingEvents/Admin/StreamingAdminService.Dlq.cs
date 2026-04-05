using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<PagedResult<DlqEntryDto>>> GetDlqEntriesAsync(
        string dlqTopic, PaginationRequest pagination, CancellationToken ct = default)
        => await _messageService.GetDlqEntriesAsync(dlqTopic, pagination, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> ReplayDlqEntryAsync(
        string dlqTopic, string entryId, CancellationToken ct = default)
        => await _messageService.ReplayDlqEntryAsync(dlqTopic, entryId, ct).ConfigureAwait(false);

    public async Task<OperationResult<int>> PurgeDlqAsync(
        string dlqTopic, CancellationToken ct = default)
        => await _messageService.PurgeDlqAsync(dlqTopic, ct).ConfigureAwait(false);
}