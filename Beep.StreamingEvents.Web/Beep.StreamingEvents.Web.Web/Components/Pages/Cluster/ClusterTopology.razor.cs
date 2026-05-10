using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Cluster;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class ClusterTopology
{
    [SupplyParameterFromQuery(Name = "cluster")] public string? ClusterId { get; set; }

    [Inject] private IClusterTopologyDomainService TopologyService { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.ClusterTopology();
    private string ClusterOverviewRoute => string.IsNullOrWhiteSpace(ClusterId) ? NavConstants.Cluster : NavConstants.ClusterDetail(ClusterId);

    protected override async Task OnParametersSetAsync()
    {
        _breadcrumbs = BreadcrumbFactory.ClusterTopology(ClusterId);
        await TopologyService.LoadAsync();
    }

    private async Task OpenRegisterNode()
    {
        var dialog = await DialogService.ShowAsync<NodeWizard>(
            "Add Node",
            new DialogOptions { MaxWidth = MaxWidth.Large, FullWidth = true, CloseButton = true });

        var result = await dialog.Result;
        if (result is not null && !result.Canceled)
            await TopologyService.LoadAsync();
    }

    private void NavigateToNode(string nodeId) =>
        Nav.NavigateTo(NavConstants.NodeDetail(nodeId, ClusterId));

    private static string FormatPercent(double? percent) =>
        percent.HasValue ? $"{percent.Value:F0}%" : "—";
}

