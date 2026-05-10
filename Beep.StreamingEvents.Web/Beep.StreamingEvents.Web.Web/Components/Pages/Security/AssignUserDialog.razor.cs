using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class AssignUserDialog
{
    [Parameter] public EventCallback<bool> OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm _form = default!;
    private bool _isValid;
    private bool _isSaving;
    private string? _error;
    private string _tenantScopeText = string.Empty;

    private readonly UserAssignmentModel _model = new();

    private static readonly string[] _availableRoles = ["Admin", "Producer", "Consumer", "SchemaAdmin", "Viewer"];

    private void ToggleRole(string role, bool add)
    {
        if (add && !_model.Roles.Contains(role))
            _model.Roles.Add(role);
        else if (!add)
            _model.Roles.Remove(role);
    }

    private async Task Submit()
    {
        await _form.ValidateAsync().ConfigureAwait(false);
        if (!_isValid) return;

        _isSaving = true;
        try
        {
            _error = null;
            _model.TenantScope = _tenantScopeText
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

            var result = await AdminClient.AssignUserRoleAsync(_model).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to assign user role";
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
