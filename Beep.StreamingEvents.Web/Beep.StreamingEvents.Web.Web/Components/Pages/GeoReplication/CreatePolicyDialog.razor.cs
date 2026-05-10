using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.GeoReplication;

public partial class CreatePolicyDialog
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm _form = default!;
    private readonly CreateReplicationPolicyViewModel _vm = new();
    private bool _isSaving;
    private string? _error;

    private async Task Submit()
    {
        await _form.ValidateAsync().ConfigureAwait(false);
        if (!_form.IsValid)
            return;

        _isSaving = true;
        _error = null;

        try
        {
            var result = await AdminClient.CreateReplicationPolicyAsync(_vm).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to create replication policy";
                return;
            }

            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            _isSaving = false;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
