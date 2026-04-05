using Beep.StreamingEvents.Web.Web.Store.EventTail;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class EventTailStream : FluxorComponent
{
    [Inject] private IState<EventTailState> EventTailState { get; set; } = default!;
    [Inject] private IDispatcher            Dispatcher     { get; set; } = default!;

    private bool IsPaused => EventTailState.Value.IsPaused;

    private string PauseIcon => IsPaused
        ? Icons.Material.Filled.PlayArrow
        : Icons.Material.Filled.Pause;

    private void TogglePause()
        => Dispatcher.Dispatch(new SetEventTailPausedAction(!IsPaused));

    private void Clear()
        => Dispatcher.Dispatch(new ClearEventTailAction());

    private static string TruncateValue(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "—";
        return value.Length <= 120 ? value : string.Concat(value.AsSpan(0, 117), "...");
    }
}
