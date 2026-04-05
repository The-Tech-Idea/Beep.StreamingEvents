using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(string topicName, MessageFilterViewModel filter, CancellationToken ct = default)
    {
        var qs = $"?pageSize={filter.PageSize}";
        if (filter.FromOffset > 0)
            qs += $"&fromOffset={filter.FromOffset}";
        if (filter.FromTimestamp.HasValue)
            qs += $"&fromTimestamp={Uri.EscapeDataString(filter.FromTimestamp.Value.ToString("O"))}";
        if (!string.IsNullOrWhiteSpace(filter.KeyFilter))
            qs += $"&keyFilter={Uri.EscapeDataString(filter.KeyFilter)}";
        if (!string.IsNullOrWhiteSpace(filter.ValueFilter))
            qs += $"&valueFilter={Uri.EscapeDataString(filter.ValueFilter)}";
        return GetAsync<PagedResult<MessageDto>>($"/api/topics/{Uri.EscapeDataString(topicName)}/messages{qs}", ct);
    }

    public Task<OperationResult<bool>> ProduceMessageAsync(ProduceMessageViewModel vm, CancellationToken ct = default)
        => PostAsync<ProduceMessageViewModel, bool>("/api/messages/produce", vm, ct);
}
