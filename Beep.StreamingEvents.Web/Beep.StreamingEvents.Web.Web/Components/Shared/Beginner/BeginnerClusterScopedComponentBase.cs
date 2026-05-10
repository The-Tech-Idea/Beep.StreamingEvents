using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;

public abstract class BeginnerClusterScopedComponentBase : ComponentBase
{
    [Parameter] public string ClusterId { get; set; } = string.Empty;

    [Inject] protected NavigationManager Nav { get; set; } = default!;

    protected bool HasClusterContext => !string.IsNullOrWhiteSpace(CurrentClusterId);
    protected string CurrentClusterId => ClusterId.Trim();
    protected string ClusterDisplayName => HasClusterContext ? Uri.UnescapeDataString(CurrentClusterId) : "Select a cluster";
    protected string ClusterWorkspaceRoute => HasClusterContext ? NavConstants.BeginnerCluster(CurrentClusterId) : NavConstants.BeginnerHome;

    protected override void OnParametersSet()
    {
        if (!HasClusterContext)
        {
            Nav.NavigateTo(NavConstants.BeginnerHome, replace: true);
        }
    }
}