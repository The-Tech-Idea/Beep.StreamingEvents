using Beep.StreamingEvents.Web.Web.Services.Auth;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Auth;

public partial class LogoutPage : ComponentBase
{
    [Inject] private IAdminAccessPageService AccessPageService { get; set; } = default!;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        await AccessPageService.LogoutAsync();
    }
}