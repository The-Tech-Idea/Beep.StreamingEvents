using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class NodeList : ComponentBase
{
    [SupplyParameterFromQuery(Name = "cluster")] public string? ClusterId { get; set; }

    private IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.ClusterNodes();
    private string ClusterOverviewRoute => string.IsNullOrWhiteSpace(ClusterId) ? NavConstants.Cluster : NavConstants.ClusterDetail(ClusterId);

    protected override void OnParametersSet()
    {
        _breadcrumbs = BreadcrumbFactory.ClusterNodes(ClusterId);
    }
}
