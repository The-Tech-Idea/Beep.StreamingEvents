using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<PagedResult<OutboxEntryDto>>> GetOutboxEntriesAsync(
        PaginationRequest pagination, CancellationToken ct = default)
        => await _messageService.GetOutboxEntriesAsync(pagination, ct).ConfigureAwait(false);
}