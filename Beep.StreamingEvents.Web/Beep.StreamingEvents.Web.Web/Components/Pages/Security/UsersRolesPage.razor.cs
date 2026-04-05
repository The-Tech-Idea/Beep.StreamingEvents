using Microsoft.AspNetCore.Components;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class UsersRolesPage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _showAssign;
    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<UserAssignmentDto> _users = [];

    protected override async Task OnInitializedAsync()
    {
        await LoadUsersAsync();
    }

    private async Task LoadUsersAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetUsersAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _users = [];
                _error = result.ErrorMessage ?? "Failed to load users";
                return;
            }

            _users = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OpenAssign() => _showAssign = true;

    private async Task CloseAssign(bool saved)
    {
        _showAssign = false;
        if (saved)
        {
            Snackbar.Add("User role assigned.", Severity.Success);
            await LoadUsersAsync();
        }
    }

    private async Task Revoke(string principalId)
    {
        var result = await AdminClient.RevokeUserAccessAsync(principalId);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to revoke user access";
            return;
        }

        Snackbar.Add("User access revoked.", Severity.Info);
        await LoadUsersAsync();
    }
}
