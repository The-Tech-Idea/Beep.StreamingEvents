using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(
        string topic, MessageFilterViewModel filter, CancellationToken ct = default)
        => _messageService.GetMessagesAsync(topic, filter, ct);

    public Task<OperationResult<bool>> ProduceMessageAsync(
        ProduceMessageViewModel vm, CancellationToken ct = default)
        => _messageService.ProduceMessageAsync(vm, ct);
}