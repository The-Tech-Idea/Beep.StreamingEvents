using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Constants;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    private static string TopicsRoute => $"/{ApiRouteConstants.Topics}";

    public Task<OperationResult<PagedResult<TopicSummaryDto>>> GetTopicsAsync(int page = 1, int pageSize = 25, string? search = null, CancellationToken ct = default)
    {
        var url = $"{TopicsRoute}?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"&search={Uri.EscapeDataString(search)}";
        return GetAsync<PagedResult<TopicSummaryDto>>(url, ct);
    }

    public Task<OperationResult<TopicDetailDto>> GetTopicDetailAsync(string topicName, CancellationToken ct = default)
        => GetAsync<TopicDetailDto>($"{TopicsRoute}/{Uri.EscapeDataString(topicName)}", ct);

    public Task<OperationResult<TopicDetailDto>> CreateTopicAsync(TopicCreateViewModel vm, CancellationToken ct = default)
        => PostAsync<TopicCreateViewModel, TopicDetailDto>(TopicsRoute, vm, ct);

    public Task<OperationResult<bool>> DeleteTopicAsync(string topicName, CancellationToken ct = default)
        => DeleteAsync($"{TopicsRoute}/{Uri.EscapeDataString(topicName)}", ct);

    public Task<OperationResult<bool>> UpdateTopicConfigAsync(string topicName, Dictionary<string, string> config, CancellationToken ct = default)
        => PatchAsync<Dictionary<string, string>, bool>($"{TopicsRoute}/{Uri.EscapeDataString(topicName)}/config", config, ct);
}
