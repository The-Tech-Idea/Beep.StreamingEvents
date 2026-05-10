using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Settings;

public partial class BeginnerSettings : ComponentBase
{
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private IDemoModeService DemoService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private bool IsBeginnerMode => ModeService.CurrentMode == UIMode.Beginner;
    private string CurrentModeStatusText => IsBeginnerMode ? "Simple View Active" : "Advanced View Active";
    private string CurrentModeHeading => IsBeginnerMode
        ? "You are using the beginner workspace"
        : "You are using the advanced workspace";
    private string CurrentModeDescription => IsBeginnerMode
        ? "This view keeps the core workflow front and center. Switch only when you want detailed metrics, connectors, functions, and full cluster administration."
        : "This view exposes the full platform: grouped admin navigation, monitoring, integrations, and cluster controls. Return to Simple View when you want a narrower task-focused workspace.";
    private string DemoStatusText => DemoService.IsDemoMode ? "Demo mode is on" : "Demo mode is off";
    private Color DemoStatusColor => DemoService.IsDemoMode ? Color.Warning : Color.Success;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        await ModeService.LoadModeAsync().ConfigureAwait(false);
        await DemoService.LoadStateAsync().ConfigureAwait(false);
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);
    }

    private async Task SwitchToSimpleAsync()
    {
        await ModeService.SetModeAsync(UIMode.Beginner).ConfigureAwait(false);
        Nav.NavigateTo(NavConstants.BeginnerHome);
    }

    private async Task SwitchToAdvancedAsync()
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(NavConstants.AdminWorkspace);
    }

    private async Task EnableDemo()
    {
        await DemoService.EnableDemoAsync().ConfigureAwait(false);
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);
    }

    private async Task ResetDemo()
    {
        await DemoService.ResetDemoAsync().ConfigureAwait(false);
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);
    }

    private async Task DisableDemo()
    {
        await DemoService.DisableDemoAsync().ConfigureAwait(false);
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);
    }
}