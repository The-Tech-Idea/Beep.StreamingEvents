using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class UsersRolesPage
{
    private static readonly IReadOnlyList<TableExportColumn<UserAssignmentDto>> _userExportColumns =
        UserAssignmentColumnRegistry.Columns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.SecurityUsers();

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private bool _showAssign;
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private IReadOnlyList<UserAssignmentDto> _users = [];
    private string _searchText = string.Empty;
    private string _roleFilter = string.Empty;

    private IReadOnlyList<UserAssignmentDto> FilteredUsers => _users
        .Where(MatchesFilters)
        .ToList();

    private IReadOnlyList<string> AvailableRoles => _users
        .SelectMany(user => user.Roles)
        .Where(role => !string.IsNullOrWhiteSpace(role))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(role => role, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private string EmptyStateMessage => _users.Count == 0
        ? "No users assigned."
        : "No users match the current filters.";

    protected override async Task OnInitializedAsync()
    {
        await LoadUsersAsync().ConfigureAwait(false);
    }

    private async Task LoadUsersAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetUsersAsync().ConfigureAwait(false);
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
            await LoadUsersAsync().ConfigureAwait(false);
        }
    }

    private async Task Revoke(string principalId)
    {
        var result = await AdminClient.RevokeUserAccessAsync(principalId).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to revoke user access";
            return;
        }

        Snackbar.Add("User access revoked.", Severity.Info);
        await LoadUsersAsync().ConfigureAwait(false);
    }

    private Task ExportUsersCsvAsync()
        => ExportUsersAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _userExportColumns),
            count => $"Exported {count} filtered user assignment(s) as CSV.");

    private Task ExportUsersJsonAsync()
        => ExportUsersAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _userExportColumns),
            count => $"Exported {count} filtered user assignment(s) as JSON.");

    private async Task ExportUsersAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<UserAssignmentDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredUsers;
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("user-assignments", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessageFactory(items.Count), Severity.Success);
        }
        catch (InvalidOperationException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            _isExporting = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private bool MatchesFilters(UserAssignmentDto user)
    {
        if (!string.IsNullOrWhiteSpace(_roleFilter)
            && !user.Roles.Any(role => string.Equals(role, _roleFilter, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return Contains(user.PrincipalId, _searchText)
            || Contains(user.Email, _searchText)
            || user.Roles.Any(role => Contains(role, _searchText))
            || user.TenantScope.Any(tenant => Contains(tenant, _searchText));
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);

    private static string FormatTimestamp(DateTimeOffset? value)
        => value.HasValue
            ? value.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)
            : "Never";
}
