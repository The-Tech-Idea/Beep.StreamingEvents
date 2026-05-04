using Beep.StreamingEvents.Web.Web.Services.UX;

namespace Beep.StreamingEvents.Web.Web.Store.UIMode;

public record UIModeState
{
    public Services.UX.UIMode CurrentMode { get; init; } = Services.UX.UIMode.Beginner;
    public bool IsLoading { get; init; }
    public bool PersistedMode { get; init; }
}
