using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages;

public partial class Counter : ComponentBase
{
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    protected override void OnInitialized()
        => Nav.NavigateTo(UIModeRoutePolicy.GetHomeRoute(ModeService.CurrentMode), replace: true);
}