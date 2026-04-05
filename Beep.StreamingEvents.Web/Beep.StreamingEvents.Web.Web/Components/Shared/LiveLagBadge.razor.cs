using Beep.StreamingEvents.Web.Web.Store.Consumers;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class LiveLagBadge : FluxorComponent
{
    [Inject] private IState<ConsumersState> ConsumersState { get; set; } = default!;

    private static Color LagColor(long totalLag) => totalLag switch
    {
        0         => Color.Success,
        <= 1_000  => Color.Info,
        <= 10_000 => Color.Warning,
        _         => Color.Error
    };

    private static string FormatLag(long lag) => lag switch
    {
        >= 1_000_000 => $"{lag / 1_000_000.0:F1}M",
        >= 1_000     => $"{lag / 1_000.0:F1}K",
        _            => lag.ToString("N0")
    };
}
