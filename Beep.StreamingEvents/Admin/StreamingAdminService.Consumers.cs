using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<PagedResult<ConsumerGroupSummaryDto>>> GetConsumerGroupsAsync(
        PaginationRequest pagination, CancellationToken ct = default, string? search = null, string? stateFilter = null)
        => await _consumerService.GetConsumerGroupsAsync(pagination, ct, search, stateFilter).ConfigureAwait(false);

    public async Task<OperationResult<ConsumerGroupDetailDto>> GetConsumerGroupDetailAsync(
        string groupId, CancellationToken ct = default)
        => await _consumerService.GetConsumerGroupDetailAsync(groupId, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> ResetOffsetAsync(
        ResetOffsetViewModel vm, CancellationToken ct = default)
        => await _consumerService.ResetOffsetAsync(vm, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> DeleteConsumerGroupAsync(
        string groupId, CancellationToken ct = default)
        => await _consumerService.DeleteConsumerGroupAsync(groupId, ct).ConfigureAwait(false);

    public async Task<OperationResult<ConsumerGroupLagDetailDto>> GetConsumerGroupLagDetailAsync(
        string groupId, CancellationToken ct = default)
        => await _consumerService.GetConsumerGroupLagDetailAsync(groupId, ct).ConfigureAwait(false);
}