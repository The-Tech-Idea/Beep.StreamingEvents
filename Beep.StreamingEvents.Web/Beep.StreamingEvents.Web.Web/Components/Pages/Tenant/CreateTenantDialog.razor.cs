using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Tenant;

public sealed partial class CreateTenantDialog
{
    [Parameter] public TenantDto? EditingTenant { get; set; }
    [Parameter] public EventCallback<bool> OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm _form = default!;
    private bool _isValid;
    private bool _isSaving;
    private string? _error;

    private TenantCreateViewModel _vm = new();

    protected override void OnParametersSet()
    {
        if (EditingTenant is not null)
        {
            _vm = new TenantCreateViewModel
            {
                TenantId   = EditingTenant.TenantId,
                Name = EditingTenant.Name,
                Namespace  = EditingTenant.Namespace
            };
        }
        else
        {
            _vm = new TenantCreateViewModel();
        }
    }

    private async Task Submit()
    {
        await _form.ValidateAsync().ConfigureAwait(false);
        if (!_isValid) return;

        _isSaving = true;
        _error = null;
        try
        {
            TheTechIdea.Beep.StreamandEvents.Admin.OperationResult<TenantDto> result;
            if (EditingTenant is null)
                result = await AdminClient.CreateTenantAsync(_vm).ConfigureAwait(false);
            else
                result = await AdminClient.UpdateTenantAsync(EditingTenant.TenantId, _vm).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to save tenant";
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
