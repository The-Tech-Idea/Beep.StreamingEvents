using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.GettingStarted;

public partial class GettingStarted : BeginnerClusterScopedComponentBase
{
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private string CreateTopicRoute => NavConstants.BeginnerClusterCreateTopic(CurrentClusterId);
    private string SendMessageRoute => NavConstants.BeginnerClusterSendMessage(CurrentClusterId);
    private string CreateConsumerRoute => NavConstants.BeginnerClusterCreateConsumer(CurrentClusterId);
    private string ReliabilityRoute => NavConstants.BeginnerClusterReliability(CurrentClusterId);

    private async Task SwitchToAdvancedAsync()
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(NavConstants.Dashboard);
    }

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }
}