using Beep.StreamingEvents.Web.Web.Infrastructure.Auth;
using Beep.StreamingEvents.Web.Web.Services.SignalR;
using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Layout;

public partial class AdminLayout : IAsyncDisposable
{
    [Inject] private IStreamingHubService HubService   { get; set; } = default!;
    [Inject] private ILogger<AdminLayout> Logger       { get; set; } = default!;
    [Inject] private AdminAuthService     AdminAuth    { get; set; } = default!;

    private bool _drawerOpen = true;
    private bool _darkMode;
    private readonly MudTheme _theme = new();
    private readonly CancellationTokenSource _cts = new();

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

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();
        try
        {
            await HubService.ConnectAsync(_cts.Token);

            // Subscribe to always-on push groups
            await HubService.SubscribeMetricsAsync(_cts.Token);
            await HubService.SubscribeNodeStatusAsync(_cts.Token);
            await HubService.SubscribeDlqAlertsAsync(_cts.Token);
            await HubService.SubscribeSchemaAlertsAsync(_cts.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(ex, "Failed to establish SignalR connection on layout init");
        }
    }

    private void ToggleDrawer() => _drawerOpen = !_drawerOpen;
    private void ToggleDarkMode() => _darkMode = !_darkMode;

    public async ValueTask DisposeAsync()
    {
        AdminAuth.AuthStateChanged -= OnAuthChanged;
        try
        {
            _cts.Cancel();
            await HubService.DisconnectAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(ex, "Error disconnecting SignalR hub during layout dispose");
        }
        finally
        {
            _cts.Dispose();
            if (HubService is IAsyncDisposable disposable)
                await disposable.DisposeAsync();
        }
    }
}
