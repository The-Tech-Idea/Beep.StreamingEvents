using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerTopicsPageService
{
    Task<IReadOnlyList<TopicSummaryDto>> LoadTopicsAsync(string? search);
}

public sealed class BeginnerTopicsPageService(IStreamingAdminClient adminClient) : IBeginnerTopicsPageService
{
    public async Task<IReadOnlyList<TopicSummaryDto>> LoadTopicsAsync(string? search)
    {
        var result = await adminClient.GetTopicsAsync(page: 1, pageSize: 100, search: search).ConfigureAwait(false);
        return result.IsSuccess && result.Value is not null ? result.Value.Items.ToList() : [];
    }
}