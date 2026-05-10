using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerDlqPageService
{
    Task<IReadOnlyList<DlqEntryDto>> LoadEntriesAsync();
    Task<BeginnerDlqReplayResult> ReplayEntryAsync(string entryId);
}

public sealed class BeginnerDlqPageService(IStreamingAdminClient adminClient) : IBeginnerDlqPageService
{
    public async Task<IReadOnlyList<DlqEntryDto>> LoadEntriesAsync()
    {
        var result = await adminClient.GetDlqEntriesAsync(page: 1, pageSize: 50).ConfigureAwait(false);
        return result.IsSuccess && result.Value is not null ? result.Value.Items.ToList() : [];
    }

    public async Task<BeginnerDlqReplayResult> ReplayEntryAsync(string entryId)
    {
        if (!Guid.TryParse(entryId, out var parsedId))
        {
            return new BeginnerDlqReplayResult(false, "The selected DLQ entry id is invalid.");
        }

        var result = await adminClient.ReplayDlqEntryAsync(parsedId).ConfigureAwait(false);
        return result.IsSuccess
            ? new BeginnerDlqReplayResult(true, null)
            : new BeginnerDlqReplayResult(false, result.ErrorMessage ?? "Retry failed.");
    }
}

public sealed record BeginnerDlqReplayResult(bool Succeeded, string? ErrorMessage);