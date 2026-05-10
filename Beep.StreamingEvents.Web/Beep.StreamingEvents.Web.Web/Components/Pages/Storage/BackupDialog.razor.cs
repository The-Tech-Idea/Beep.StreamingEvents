using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class BackupDialog
{
    [Parameter, EditorRequired] public EventCallback<bool> OnClose { get; set; }
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private readonly BackupRequestViewModel _model = new()
    {
        Scope = "All",
        Compression = "None"
    };

    private bool _isSaving;
    private string? _error;

    private Task Cancel() => OnClose.InvokeAsync(false);

    private async Task Submit()
    {
        _isSaving = true;
        _error = null;

        try
        {
            var result = await AdminClient.StartBackupAsync(_model).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to start backup";
                return;
            }

            await OnClose.InvokeAsync(true).ConfigureAwait(false);
        }
        finally
        {
            _isSaving = false;
        }
    }
}
