using Beep.StreamingEvents.Web.Web.Infrastructure.Auth;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Store.Connectivity;
using Beep.StreamingEvents.Web.Web.Store.Cluster;
using Beep.StreamingEvents.Web.Web.Constants;
using Fluxor;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Layout;

public partial class AdminLayout : IAsyncDisposable
{
    [Inject] private IDispatcher    Dispatcher { get; set; } = default!;
    [Inject] private AdminAuthService AdminAuth  { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IState<ClusterState> ClusterState { get; set; } = default!;
    [Inject] private IWebHostEnvironment HostEnvironment { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private bool _drawerOpen = true;
    private bool _darkMode;
    private readonly MudTheme _theme = new();

    // ── Header state ──────────────────────────────────────────────────────────
    private string  _clusterName      = "No cluster loaded";
    private string  _clusterHealth    = "Unavailable";        // Healthy | Degraded | Critical | Unavailable
    private int     _activeAlerts     = 0;
    private string  _environment      = "DEVELOPMENT";     // PRODUCTION | STAGING | DEV | TEST
    private string? _adminDisplayName;
    private string? _clusterLoadError;
    private TheTechIdea.Beep.StreamandEvents.Admin.Dtos.ClusterSummaryDto? _clusterSummary;

    protected override void OnInitialized()
    {
        _adminDisplayName = AdminAuth.DisplayName;
        _environment = HostEnvironment.EnvironmentName.ToUpperInvariant();
        SyncClusterChrome();

        AdminAuth.AuthStateChanged += OnAuthChanged;
        ClusterState.StateChanged += OnClusterStateChanged;
        Navigation.LocationChanged += OnLocationChanged;
        // Hub is NOT started automatically.
        // Go to Admin → Services and click Connect to start the hub.
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        await LoadClusterChromeAsync().ConfigureAwait(false);
    }

    private void OnAuthChanged()
    {
        _adminDisplayName = AdminAuth.DisplayName;
        InvokeAsync(StateHasChanged);
    }

    private void OnClusterStateChanged(object? sender, EventArgs args)
    {
        SyncClusterChrome();
        InvokeAsync(StateHasChanged);
    }

    private void OnLocationChanged(object? sender, Microsoft.AspNetCore.Components.Routing.LocationChangedEventArgs e)
        => _ = InvokeAsync(LoadClusterChromeAsync);

    private async Task LoadClusterChromeAsync()
    {
        var result = await AdminClient.GetClusterSummaryAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
        {
            _clusterSummary = result.Value;
            _clusterLoadError = null;
        }
        else
        {
            _clusterSummary = null;
            _clusterLoadError = result.ErrorMessage;
        }

        SyncClusterChrome();
        await InvokeAsync(StateHasChanged);
    }

    private void SyncClusterChrome()
    {
        var summary = ClusterState.Value.Summary ?? _clusterSummary;
        var error = ClusterState.Value.Error ?? _clusterLoadError;

        if (summary is null)
        {
            _clusterName = error is null ? "No cluster loaded" : "Admin API unavailable";
            _clusterHealth = "Unavailable";
            return;
        }

        _clusterName = string.IsNullOrWhiteSpace(summary.ClusterId) ? "Current cluster" : summary.ClusterId;
        _clusterHealth = summary.OfflinePartitions > 0
            ? "Critical"
            : summary.UnderReplicatedPartitions > 0
                ? "Degraded"
                : "Healthy";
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
        ClusterState.StateChanged -= OnClusterStateChanged;
        Navigation.LocationChanged -= OnLocationChanged;
        return ValueTask.CompletedTask;
    }
}
