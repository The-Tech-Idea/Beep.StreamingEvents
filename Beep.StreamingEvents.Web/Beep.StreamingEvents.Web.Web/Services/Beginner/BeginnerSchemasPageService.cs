using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerSchemasPageService
{
    Task<IReadOnlyList<SchemaDto>> LoadSchemasAsync();
}

public sealed class BeginnerSchemasPageService(IStreamingAdminClient adminClient) : IBeginnerSchemasPageService
{
    public async Task<IReadOnlyList<SchemaDto>> LoadSchemasAsync()
    {
        var result = await adminClient.GetSchemasAsync(page: 1, pageSize: 100).ConfigureAwait(false);
        return result.IsSuccess && result.Value is not null ? result.Value.Items.ToList() : [];
    }
}