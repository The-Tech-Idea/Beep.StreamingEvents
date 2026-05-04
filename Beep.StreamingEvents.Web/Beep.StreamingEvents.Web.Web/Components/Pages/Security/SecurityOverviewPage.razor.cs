using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class SecurityOverviewPage : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private bool _isLoading;
    private string? _error;

    private int _userCount;
    private int _roleCount;
    private int _activeKeyCount;
    private int _totalKeyCount;
    private int _auditCount;
    private DateTimeOffset? _recentAuditEntry;
    private string _authProvider = "Not configured";
    private string _authStatus = "Checking...";
    private Color _authColor = Color.Default;

    private void GoToUsers() => Nav.NavigateTo(NavConstants.SecurityUsers);
    private void GoToApiKeys() => Nav.NavigateTo(NavConstants.SecurityApiKeys);
    private void GoToAuditLog() => Nav.NavigateTo(NavConstants.SecurityAudit);
    private void GoToAuthConfig() => Nav.NavigateTo(NavConstants.SecurityAuth);

    protected override async Task OnInitializedAsync()
    {
        await LoadOverviewAsync();
    }

    private async Task LoadOverviewAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            await Task.WhenAll(
                LoadUserStatsAsync(),
                LoadApiKeyStatsAsync(),
                LoadAuditStatsAsync(),
                LoadAuthConfigAsync());
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadUserStatsAsync()
    {
        try
        {
            var usersResult = await AdminClient.GetUsersAsync();
            if (usersResult.IsSuccess && usersResult.Value is not null)
            {
                _userCount = usersResult.Value.Count;
                _roleCount = usersResult.Value
                    .SelectMany(user => user.Roles)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
            }
        }
        catch { /* API may not exist yet */ }
    }

    private async Task LoadApiKeyStatsAsync()
    {
        try
        {
            var result = await AdminClient.GetApiKeysAsync();
            if (result.IsSuccess && result.Value is not null)
            {
                _totalKeyCount = result.Value.Count;
                _activeKeyCount = result.Value.Count(key => string.Equals(key.Status, "Active", StringComparison.OrdinalIgnoreCase));
            }
        }
        catch { /* API may not exist yet */ }
    }

    private async Task LoadAuditStatsAsync()
    {
        try
        {
            var totalCountTask = AdminClient.GetAuditLogTotalCountAsync(new AuditLogFilter());
            var entriesTask = AdminClient.GetAuditLogsAsync(new AuditLogFilter(), 1, 1);

            await Task.WhenAll(totalCountTask, entriesTask);

            if (totalCountTask.Result.IsSuccess)
                _auditCount = totalCountTask.Result.Value;

            if (entriesTask.Result.IsSuccess && entriesTask.Result.Value is { Count: > 0 })
                _recentAuditEntry = entriesTask.Result.Value[0].Timestamp;
        }
        catch { /* API may not exist yet */ }
    }

    private async Task LoadAuthConfigAsync()
    {
        try
        {
            var result = await AdminClient.GetAuthConfigAsync();
            if (result.IsSuccess && result.Value is not null)
            {
                _authProvider = string.IsNullOrWhiteSpace(result.Value.Mode) ? "Configured" : result.Value.Mode;
                var isDisabled = string.Equals(result.Value.Mode, AuthMode.Disabled, StringComparison.OrdinalIgnoreCase);
                _authStatus = isDisabled
                    ? "Disabled"
                    : string.IsNullOrWhiteSpace(result.Value.Authority)
                        ? "Configured locally"
                        : "External authority configured";
                _authColor = isDisabled ? Color.Warning : Color.Success;
            }
        }
        catch
        {
            _authProvider = "Unknown";
            _authStatus = "Could not load";
            _authColor = Color.Error;
        }
    }
}
