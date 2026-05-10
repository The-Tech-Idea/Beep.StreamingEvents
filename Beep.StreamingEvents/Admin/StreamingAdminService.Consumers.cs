using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public Task<OperationResult<PagedResult<ConsumerGroupSummaryDto>>> GetConsumerGroupsAsync(
        PaginationRequest pagination, CancellationToken ct = default, string? search = null, string? stateFilter = null)
        => _consumerService.GetConsumerGroupsAsync(pagination, ct, search, stateFilter);

    public Task<OperationResult<ConsumerGroupDetailDto>> GetConsumerGroupDetailAsync(
        string groupId, CancellationToken ct = default)
        => _consumerService.GetConsumerGroupDetailAsync(groupId, ct);

    public Task<OperationResult<bool>> ResetOffsetAsync(
        ResetOffsetViewModel vm, CancellationToken ct = default)
        => _consumerService.ResetOffsetAsync(vm, ct);

    public Task<OperationResult<bool>> DeleteConsumerGroupAsync(
        string groupId, CancellationToken ct = default)
        => _consumerService.DeleteConsumerGroupAsync(groupId, ct);

    public Task<OperationResult<ConsumerGroupLagDetailDto>> GetConsumerGroupLagDetailAsync(
        string groupId, CancellationToken ct = default)
        => _consumerService.GetConsumerGroupLagDetailAsync(groupId, ct);
}