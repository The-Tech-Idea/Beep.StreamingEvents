using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Reliability;

public sealed partial class ReplayDlqDialog : ComponentBase
{
    [Parameter] public DlqEntryDto Entry { get; set; } = default!;
    [Parameter] public EventCallback<bool> OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private bool _overrideTopic;
    private string _customTopic = string.Empty;
    private bool _sending;
    private string _errorMsg = string.Empty;

    private async Task SubmitReplay()
    {
        if (_overrideTopic && string.IsNullOrWhiteSpace(_customTopic))
        {
            _errorMsg = "Please enter a target topic.";
            return;
        }

        _errorMsg = string.Empty;
        _sending = true;

        if (!Guid.TryParse(Entry.EntryId, out var entryGuid))
        {
            _errorMsg = $"Invalid entry ID format: {Entry.EntryId}";
            _sending = false;
            return;
        }

        var result = await AdminClient.ReplayDlqEntryAsync(entryGuid).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _errorMsg = result.ErrorMessage ?? "Failed to replay DLQ entry";
            _sending = false;
            return;
        }

        _sending = false;

        await OnClose.InvokeAsync(true).ConfigureAwait(false);
    }
}
