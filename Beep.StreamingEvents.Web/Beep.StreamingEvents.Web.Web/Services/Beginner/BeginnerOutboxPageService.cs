using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerOutboxPageService
{
    Task<IReadOnlyList<OutboxEntryDto>> LoadEntriesAsync();
}

public sealed class BeginnerOutboxPageService(IStreamingAdminClient adminClient) : IBeginnerOutboxPageService
{
    public async Task<IReadOnlyList<OutboxEntryDto>> LoadEntriesAsync()
    {
        var result = await adminClient.GetOutboxEntriesAsync(page: 1, pageSize: 50).ConfigureAwait(false);
        return result.IsSuccess && result.Value is not null ? result.Value.Items.ToList() : [];
    }
}