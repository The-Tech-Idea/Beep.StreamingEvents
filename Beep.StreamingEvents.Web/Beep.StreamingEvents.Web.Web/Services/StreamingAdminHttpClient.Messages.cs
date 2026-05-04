using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    private static string MessagesRoute => $"/{ApiRouteConstants.Messages}";

    public Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(string topicName, MessageFilterViewModel filter, CancellationToken ct = default)
    {
        var query = new List<string> { $"pageSize={filter.PageSize}" };
        if (filter.FromOffset > 0)
            query.Add($"fromOffset={filter.FromOffset}");
        if (filter.FromTimestamp.HasValue)
            query.Add($"fromTimestamp={Uri.EscapeDataString(filter.FromTimestamp.Value.ToString("O"))}");
        if (filter.ToTimestamp.HasValue)
            query.Add($"toTimestamp={Uri.EscapeDataString(filter.ToTimestamp.Value.ToString("O"))}");
        if (!string.IsNullOrWhiteSpace(filter.KeyFilter))
            query.Add($"keyFilter={Uri.EscapeDataString(filter.KeyFilter)}");
        if (!string.IsNullOrWhiteSpace(filter.ValueFilter))
            query.Add($"valueFilter={Uri.EscapeDataString(filter.ValueFilter)}");
        if (!string.IsNullOrWhiteSpace(filter.HeaderFilter))
            query.Add($"headerFilter={Uri.EscapeDataString(filter.HeaderFilter)}");

        return GetAsync<PagedResult<MessageDto>>($"{MessagesRoute}/{Uri.EscapeDataString(topicName)}?{string.Join("&", query)}", ct);
    }

    public Task<OperationResult<bool>> ProduceMessageAsync(ProduceMessageViewModel vm, CancellationToken ct = default)
        => PostAsync<ProduceMessageViewModel, bool>(MessagesRoute, vm, ct);
}
