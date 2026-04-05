using Beep.StreamingEvents.Web.Web.Store.Cluster;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class ClusterStatusBadge : FluxorComponent
{
    [Inject] private IState<ClusterState> ClusterState { get; set; } = default!;
    [Inject] private IDispatcher          Dispatcher   { get; set; } = default!;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        if (ClusterState.Value.Summary is null && !ClusterState.Value.IsLoading)
            Dispatcher.Dispatch(new LoadClusterAction());
    }

    private string StatusIcon => ClusterState.Value.Error is not null
        ? Icons.Material.Filled.ErrorOutline
        : Icons.Material.Filled.CheckCircleOutline;

    private Color StatusColor => ClusterState.Value.Error is not null
        ? Color.Error
        : Color.Success;
}
