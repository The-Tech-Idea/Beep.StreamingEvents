using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerConsumersPageService
{
    Task<IReadOnlyList<ConsumerGroupSummaryDto>> LoadConsumersAsync();
}

public sealed class BeginnerConsumersPageService(IStreamingAdminClient adminClient) : IBeginnerConsumersPageService
{
    public async Task<IReadOnlyList<ConsumerGroupSummaryDto>> LoadConsumersAsync()
    {
        var result = await adminClient.GetConsumerGroupsAsync(page: 1, pageSize: 100).ConfigureAwait(false);
        return result.IsSuccess && result.Value is not null ? result.Value.Items.ToList() : [];
    }
}