using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.EventTail;

public static class EventTailReducers
{
    private const int MaxEntries = 500;

    [ReducerMethod]
    public static EventTailState OnPushEntry(EventTailState state, PushEventTailEntryAction action)
    {
        if (state.IsPaused)
            return state;

        var entries = state.Entries.Append(action.Entry).TakeLast(MaxEntries).ToList().AsReadOnly();
        return state with { Entries = entries };
    }

    [ReducerMethod(typeof(ClearEventTailAction))]
    public static EventTailState OnClear(EventTailState state) =>
        state with { Entries = [] };

    [ReducerMethod]
    public static EventTailState OnSetPaused(EventTailState state, SetEventTailPausedAction action) =>
        state with { IsPaused = action.IsPaused };
}
