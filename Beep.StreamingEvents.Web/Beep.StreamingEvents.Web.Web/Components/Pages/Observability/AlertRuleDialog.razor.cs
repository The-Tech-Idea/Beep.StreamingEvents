using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Observability;

public sealed partial class AlertRuleDialog
{
    [Parameter] public EventCallback<bool> OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm _form = default!;
    private bool _isValid;
    private bool _isSaving;
    private string? _error;

    private readonly AlertRuleCreateViewModel _vm = new();

    private async Task Submit()
    {
        await _form.ValidateAsync().ConfigureAwait(false);
        if (!_isValid) return;

        _isSaving = true;
        _error = null;
        try
        {
            var result = await AdminClient.CreateAlertRuleAsync(_vm).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to create alert rule";
                return;
            }

            await OnClose.InvokeAsync(true).ConfigureAwait(false);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private Task Cancel() => OnClose.InvokeAsync(false);
}
