using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Connectors;

public partial class CreateConnectorDialog
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm _form = default!;
    private readonly CreateConnectorViewModel _vm = new();
    private bool _isSubmitting;
    private string? _error;

    private async Task Submit()
    {
        await _form.ValidateAsync();
        if (_form.IsValid)
        {
            _isSubmitting = true;
            _error = null;

            try
            {
                var result = await AdminClient.CreateConnectorAsync(_vm);
                if (result.IsSuccess)
                {
                    MudDialog.Close(DialogResult.Ok(true));
                    return;
                }

                _error = result.ErrorMessage ?? "Failed to create connector";
            }
            finally
            {
                _isSubmitting = false;
            }
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
