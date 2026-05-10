using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Navigation;

public partial class LegacyRouteRedirect : ComponentBase
{
    [Inject] private NavigationManager Nav { get; set; } = default!;

    [Parameter] public string? rest { get; set; }

    protected override void OnInitialized()
    {
        var target = LegacyRouteMap.TryMap(Nav.ToBaseRelativePath(Nav.Uri)) ?? NavConstants.Dashboard;
        Nav.NavigateTo(target, replace: true);
    }
}