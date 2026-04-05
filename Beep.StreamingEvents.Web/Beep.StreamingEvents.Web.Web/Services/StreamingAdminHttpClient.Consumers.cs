using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Constants;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    private static string ConsumersRoute => $"/{ApiRouteConstants.Consumers}";

    public Task<OperationResult<PagedResult<ConsumerGroupSummaryDto>>> GetConsumerGroupsAsync(int page = 1, int pageSize = 25, string? search = null, string? stateFilter = null, CancellationToken ct = default)
    {
        var url = $"{ConsumersRoute}?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"&search={Uri.EscapeDataString(search)}";
        if (!string.IsNullOrWhiteSpace(stateFilter))
            url += $"&stateFilter={Uri.EscapeDataString(stateFilter)}";
        return GetAsync<PagedResult<ConsumerGroupSummaryDto>>(url, ct);
    }

    public Task<OperationResult<ConsumerGroupDetailDto>> GetConsumerGroupDetailAsync(string groupId, CancellationToken ct = default)
        => GetAsync<ConsumerGroupDetailDto>($"{ConsumersRoute}/{Uri.EscapeDataString(groupId)}", ct);

    public Task<OperationResult<ConsumerGroupLagDetailDto>> GetConsumerGroupLagDetailAsync(string groupId, CancellationToken ct = default)
        => GetAsync<ConsumerGroupLagDetailDto>($"{ConsumersRoute}/{Uri.EscapeDataString(groupId)}/lag", ct);

    public Task<OperationResult<bool>> ResetOffsetAsync(string groupId, ResetOffsetViewModel vm, CancellationToken ct = default)
        => PostAsync<ResetOffsetViewModel, bool>($"{ConsumersRoute}/reset-offset", string.IsNullOrWhiteSpace(vm.GroupId) ? vm with { GroupId = groupId } : vm, ct);

    public Task<OperationResult<bool>> DeleteConsumerGroupAsync(string groupId, CancellationToken ct = default)
        => DeleteAsync($"{ConsumersRoute}/{Uri.EscapeDataString(groupId)}", ct);
}
