using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Functions;

public partial class DeployFunctionDialog
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm _form = default!;
    private readonly DeployFunctionViewModel _model = new();
    private bool _isSubmitting;
    private string? _error;

    private async Task Submit()
    {
        await _form.ValidateAsync().ConfigureAwait(false);
        if (_form.IsValid)
        {
            _isSubmitting = true;
            _error = null;

            try
            {
                var result = await AdminClient.DeployFunctionAsync(_model).ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    MudDialog.Close(DialogResult.Ok(true));
                    return;
                }

                _error = result.ErrorMessage ?? "Failed to deploy function";
            }
            finally
            {
                _isSubmitting = false;
            }
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
