using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Security;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class SecurityOverviewPage : ComponentBase
{
    [Inject] private ISecurityOverviewPageService PageService { get; set; } = default!;
    [Inject] private ISecurityOverviewDomainService DomainService { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Security();

    private bool _isLoading;
    private string? _error;

    private int _userCount;
    private int _roleCount;
    private int _activeKeyCount;
    private int _totalKeyCount;
    private int _auditCount;
    private DateTimeOffset? _recentAuditEntry;
    private SecurityOverviewViewState _viewState = new(
        AuthProvider: "Not configured",
        AuthStatus: "Checking...",
        AuthColor: Color.Default,
        RecentAuditLabel: "Checking...");

    private string _authProvider => _viewState.AuthProvider;
    private string _authStatus => _viewState.AuthStatus;
    private Color _authColor => _viewState.AuthColor;
    private string RecentAuditLabel => _viewState.RecentAuditLabel;
    private IReadOnlyList<SecuritySnapshotRow> SnapshotRows =>
    [
        new("Users & roles", $"{_userCount} users · {_roleCount} roles", "Identity ownership and access assignments.", NavConstants.SecurityUsers, "Open users", Color.Primary),
        new("API keys", $"{_activeKeyCount} active · {_totalKeyCount} total", "Machine-to-machine access and key lifecycle.", NavConstants.SecurityApiKeys, "Open keys", Color.Warning),
        new("Audit visibility", _auditCount.ToString("N0"), RecentAuditLabel, NavConstants.SecurityAudit, "Open audit", Color.Info),
        new("Auth configuration", _authProvider, _authStatus, NavConstants.SecurityAuth, "Open auth config", _authColor)
    ];

    protected override async Task OnInitializedAsync()
    {
        await LoadOverviewAsync().ConfigureAwait(false);
    }

    private async Task LoadOverviewAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var snapshot = await PageService.LoadSnapshotAsync().ConfigureAwait(false);
            _userCount = snapshot.UserCount;
            _roleCount = snapshot.RoleCount;
            _activeKeyCount = snapshot.ActiveKeyCount;
            _totalKeyCount = snapshot.TotalKeyCount;
            _auditCount = snapshot.AuditCount;
            _recentAuditEntry = snapshot.RecentAuditEntry;
            _viewState = DomainService.BuildViewState(snapshot, loadFailed: false);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _viewState = DomainService.BuildViewState(
                new SecurityOverviewSnapshot(0, 0, 0, 0, 0, null, null, null, true),
                loadFailed: true);
        }
        finally
        {
            _isLoading = false;
        }
    }
}

internal sealed record SecuritySnapshotRow(
    string Title,
    string Value,
    string Detail,
    string Route,
    string ActionText,
    Color AccentColor);
