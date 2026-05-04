using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.UIMode;

public sealed class UIModeReducers
{
    [ReducerMethod]
    public static UIModeState ReduceLoadModeAction(UIModeState state, LoadModeAction action) =>
        state with { IsLoading = true };

    [ReducerMethod]
    public static UIModeState ReduceLoadModeSuccessAction(UIModeState state, LoadModeSuccessAction action) =>
        state with { CurrentMode = action.Mode, IsLoading = false, PersistedMode = true };

    [ReducerMethod]
    public static UIModeState ReduceSetModeAction(UIModeState state, SetModeAction action) =>
        state with { CurrentMode = action.Mode, PersistedMode = true };
}
