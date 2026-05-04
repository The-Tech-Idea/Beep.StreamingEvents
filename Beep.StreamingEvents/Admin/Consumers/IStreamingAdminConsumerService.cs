using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Consumers;

/// <summary>
/// Internal seam that owns consumer-group admin operations: list, detail, offset reset,
/// and per-partition lag detail.  Extracted from <see cref="StreamingAdminService"/> to
/// encapsulate the optional <see cref="LagCalculatorService"/> behind a focused service
/// boundary rather than an optional field on the root admin.
/// </summary>
public interface IStreamingAdminConsumerService
{
    Task<OperationResult<PagedResult<ConsumerGroupSummaryDto>>> GetConsumerGroupsAsync(
        PaginationRequest pagination, CancellationToken ct = default, string? search = null, string? stateFilter = null);

    Task<OperationResult<ConsumerGroupDetailDto>> GetConsumerGroupDetailAsync(
        string groupId, CancellationToken ct = default);

    Task<OperationResult<bool>> ResetOffsetAsync(
        ResetOffsetViewModel vm, CancellationToken ct = default);

    Task<OperationResult<bool>> DeleteConsumerGroupAsync(
        string groupId, CancellationToken ct = default);

    Task<OperationResult<ConsumerGroupLagDetailDto>> GetConsumerGroupLagDetailAsync(
        string groupId, CancellationToken ct = default);

    bool HasLagCalculator { get; }

    void SetLagCalculator(LagCalculatorService service);
}
