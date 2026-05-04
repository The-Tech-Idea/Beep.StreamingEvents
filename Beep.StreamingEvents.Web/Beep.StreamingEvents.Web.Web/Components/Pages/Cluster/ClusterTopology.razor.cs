using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Cluster;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class ClusterTopology
{
    [Inject] private IClusterTopologyDomainService TopologyService { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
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
        Nav.NavigateTo(NavConstants.NodeDetail(nodeId));

    private static string FormatPercent(double? percent) =>
        percent.HasValue ? $"{percent.Value:F0}%" : "—";
}

