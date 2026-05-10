using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public Task<OperationResult<PagedResult<OutboxEntryDto>>> GetOutboxEntriesAsync(
        PaginationRequest pagination, CancellationToken ct = default)
        => _messageService.GetOutboxEntriesAsync(pagination, ct);
}