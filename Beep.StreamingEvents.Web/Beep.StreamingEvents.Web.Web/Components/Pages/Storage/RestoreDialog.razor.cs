using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class RestoreDialog
{
    [Parameter, EditorRequired] public BackupInfoDto? Backup { get; set; }
    [Parameter, EditorRequired] public EventCallback<bool> OnClose { get; set; }
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private readonly RestoreRequestViewModel _model = new()
    {
        RestoreMode = "FullOverwrite"
    };

    private bool _isSaving;
    private string? _error;

    protected override void OnParametersSet()
    {
        if (Backup is not null)
            _model.BackupId = Backup.BackupId;
    }

    private Task Cancel() => OnClose.InvokeAsync(false);

    private async Task Submit()
    {
        _isSaving = true;
        _error = null;

        try
        {
            var result = await AdminClient.RestoreBackupAsync(_model).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to start restore";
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
