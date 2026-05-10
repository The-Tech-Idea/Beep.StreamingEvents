using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerSagaPageService
{
    Task<IReadOnlyList<SagaInstanceDto>> LoadSagasAsync();
}

public sealed class BeginnerSagaPageService(IStreamingAdminClient adminClient) : IBeginnerSagaPageService
{
    public async Task<IReadOnlyList<SagaInstanceDto>> LoadSagasAsync()
    {
        var result = await adminClient.GetSagaInstancesAsync(page: 1, pageSize: 50).ConfigureAwait(false);
        return result.IsSuccess && result.Value is not null ? result.Value.Items.ToList() : [];
    }
}