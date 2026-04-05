using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<IReadOnlyList<MessageDto>>> GetMessagesAsync(
        string topic, MessageFilterViewModel filter, CancellationToken ct = default)
        => await _messageService.GetMessagesAsync(topic, filter, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> ProduceMessageAsync(
        ProduceMessageViewModel vm, CancellationToken ct = default)
        => await _messageService.ProduceMessageAsync(vm, ct).ConfigureAwait(false);
}