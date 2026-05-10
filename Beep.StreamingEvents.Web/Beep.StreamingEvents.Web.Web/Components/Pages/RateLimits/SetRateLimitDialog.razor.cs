using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.RateLimits;

public partial class SetRateLimitDialog
{
    [Parameter] public string? InitialClientId { get; set; }
    [Parameter] public string? InitialTopic { get; set; }

    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm _form = default!;
    private readonly SetRateLimitViewModel _model = new();
    private bool _isSaving;
    private string? _error;

    protected override void OnParametersSet()
    {
        if (!string.IsNullOrWhiteSpace(InitialClientId))
            _model.ClientId = InitialClientId;

        if (!string.IsNullOrWhiteSpace(InitialTopic))
            _model.Topic = InitialTopic;
    }

    private async Task Submit()
    {
        await _form.ValidateAsync().ConfigureAwait(false);
        if (!_form.IsValid)
            return;

        _isSaving = true;
        _error = null;

        try
        {
            var result = await AdminClient.SetRateLimitAsync(_model).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to save rate limit";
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
