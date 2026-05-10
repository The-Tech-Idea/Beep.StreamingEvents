using Beep.StreamingEvents.Web.Web.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Store.Connectivity;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Admin;

public sealed partial class ServicesPage : FluxorComponent
{
    [SupplyParameterFromQuery(Name = "cluster")] public string? ClusterId { get; set; }

    [Inject] private IState<ConnectivityState> Connectivity { get; set; } = default!;
    [Inject] private IDispatcher Dispatcher { get; set; } = default!;

    private IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.ClusterServices();
    private string ClusterOverviewRoute => string.IsNullOrWhiteSpace(ClusterId) ? Beep.StreamingEvents.Web.Web.Constants.NavConstants.Cluster : Beep.StreamingEvents.Web.Web.Constants.NavConstants.ClusterDetail(ClusterId);

    protected override void OnParametersSet()
    {
        _breadcrumbs = BreadcrumbFactory.ClusterServices(ClusterId);
        base.OnParametersSet();
    }

    // ── Hub control helpers ───────────────────────────────────────────────

    private bool CannotStart =>
        Connectivity.Value.IsBusy ||
        Connectivity.Value.HubStatus is ServiceState.Running or ServiceState.Starting;

    private bool CannotStop =>
        Connectivity.Value.IsBusy ||
        Connectivity.Value.HubStatus is ServiceState.Stopped;

    private bool CannotSuspend =>
        Connectivity.Value.IsBusy ||
        Connectivity.Value.HubStatus is not ServiceState.Running;

    private bool CannotResume =>
        Connectivity.Value.IsBusy ||
        Connectivity.Value.HubStatus is not ServiceState.Suspended;

    private bool CannotReconnect => Connectivity.Value.IsBusy;

    private string HubStatusLabel => Connectivity.Value.HubStatus switch
    {
        ServiceState.Stopped   => "Stopped",
        ServiceState.Starting  => "Connecting",
        ServiceState.Running   => "Connected",
        ServiceState.Suspended => "Suspended",
        ServiceState.Stopping  => "Stopping",
        ServiceState.Error     => "Error",
        _                      => "Unknown"
    };

    private Color HubChipColor => Connectivity.Value.HubStatus switch
    {
        ServiceState.Running   => Color.Success,
        ServiceState.Starting  => Color.Info,
        ServiceState.Suspended => Color.Warning,
        ServiceState.Stopping  => Color.Warning,
        ServiceState.Error     => Color.Error,
        _                      => Color.Default
    };

    private string HubChipIcon => Connectivity.Value.HubStatus switch
    {
        ServiceState.Running   => Icons.Material.Filled.CheckCircle,
        ServiceState.Starting  => Icons.Material.Filled.Sync,
        ServiceState.Suspended => Icons.Material.Filled.Pause,
        ServiceState.Stopping  => Icons.Material.Filled.Sync,
        ServiceState.Error     => Icons.Material.Filled.Error,
        _                      => Icons.Material.Filled.Cancel
    };
}
