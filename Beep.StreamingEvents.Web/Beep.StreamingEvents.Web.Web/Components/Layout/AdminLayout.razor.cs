using Beep.StreamingEvents.Web.Web.Infrastructure.Auth;
using Beep.StreamingEvents.Web.Web.Store.Connectivity;
using Beep.StreamingEvents.Web.Web.Constants;
using Fluxor;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Layout;

public partial class AdminLayout : IAsyncDisposable
{
    [Inject] private IDispatcher    Dispatcher { get; set; } = default!;
    [Inject] private AdminAuthService AdminAuth  { get; set; } = default!;

    private bool _drawerOpen = true;
    private bool _darkMode;
    private readonly MudTheme _theme = new();

    // ── Header state ──────────────────────────────────────────────────────────
    private string  _clusterName      = "beep-cluster-prod";
    private string  _clusterHealth    = "Healthy";        // Healthy | Degraded | Critical
    private int     _activeAlerts     = 0;
    private string  _environment      = "PRODUCTION";     // PRODUCTION | STAGING | DEV | TEST
    private string? _adminDisplayName;

    protected override void OnInitialized()
    {
        _adminDisplayName = AdminAuth.DisplayName;
        AdminAuth.AuthStateChanged += OnAuthChanged;
        // Hub is NOT started automatically.
        // Go to Admin → Services and click Connect to start the hub.
    }

    private void OnAuthChanged()
    {
        _adminDisplayName = AdminAuth.DisplayName;
        InvokeAsync(StateHasChanged);
    }

    private Color ClusterHealthColor => _clusterHealth switch
    {
        "Healthy"  => Color.Success,
        "Degraded" => Color.Warning,
        _          => Color.Error
    };
    private string ClusterHealthDot => _clusterHealth switch
    {
        "Healthy"  => "healthy",
        "Degraded" => "warning",
        _          => "error"
    };
    private Color EnvColor => _environment switch
    {
        "PRODUCTION" => Color.Error,
        "STAGING"    => Color.Warning,
        _            => Color.Info
    };

    private void ToggleDrawer() => _drawerOpen = !_drawerOpen;
    private void ToggleDarkMode() => _darkMode = !_darkMode;

    public ValueTask DisposeAsync()
    {
        AdminAuth.AuthStateChanged -= OnAuthChanged;
        return ValueTask.CompletedTask;
    }
}
