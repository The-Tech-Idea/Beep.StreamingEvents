using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Consumers;

public static class ConsumersReducers
{
    [ReducerMethod(typeof(LoadConsumersAction))]
    public static ConsumersState OnLoad(ConsumersState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ConsumersState OnLoadSuccess(ConsumersState state, LoadConsumersSuccessAction action) =>
        state with { IsLoading = false, Groups = action.Groups };

    [ReducerMethod]
    public static ConsumersState OnLoadFailed(ConsumersState state, LoadConsumersFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(LoadConsumerDetailAction))]
    public static ConsumersState OnLoadDetail(ConsumersState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ConsumersState OnLoadDetailSuccess(ConsumersState state, LoadConsumerDetailSuccessAction action) =>
        state with { IsLoading = false, SelectedGroup = action.Group };

    [ReducerMethod]
    public static ConsumersState OnLoadDetailFailed(ConsumersState state, LoadConsumerDetailFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(ResetOffsetAction))]
    public static ConsumersState OnResetOffset(ConsumersState state) =>
        state with { IsResettingOffset = true, Error = null };

    [ReducerMethod]
    public static ConsumersState OnResetOffsetSuccess(ConsumersState state, ResetOffsetSuccessAction _) =>
        state with { IsResettingOffset = false };

    [ReducerMethod]
    public static ConsumersState OnResetOffsetFailed(ConsumersState state, ResetOffsetFailedAction action) =>
        state with { IsResettingOffset = false, Error = action.Error };

    [ReducerMethod]
    public static ConsumersState OnDeleteSuccess(ConsumersState state, DeleteConsumerGroupSuccessAction action)
    {
        if (state.Groups is null) return state;
        var updated = state.Groups.Items.Where(g => g.GroupId != action.GroupId).ToList();
        var newGroups = TheTechIdea.Beep.StreamandEvents.Admin.Dtos.PagedResult<TheTechIdea.Beep.StreamandEvents.Admin.Dtos.ConsumerGroupSummaryDto>.From(
            updated, state.Groups.TotalCount - 1, state.Groups.Page, state.Groups.PageSize);
        return state with { Groups = newGroups };
    }

    [ReducerMethod]
    public static ConsumersState OnDeleteFailed(ConsumersState state, DeleteConsumerGroupFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static ConsumersState OnSelect(ConsumersState state, SelectConsumerGroupAction action) =>
        state with { SelectedGroup = action.Group };

    // ── SignalR push: upsert consumer lag update, keep last per group ────────
    [ReducerMethod]
    public static ConsumersState OnPushLagUpdate(ConsumersState state, PushConsumerLagUpdateAction action)
    {
        var existing = state.LiveLagUpdates.ToList();
        var idx = existing.FindIndex(u => u.GroupId == action.Update.GroupId);
        if (idx >= 0)
            existing[idx] = action.Update;
        else
            existing.Add(action.Update);
        return state with { LiveLagUpdates = existing.AsReadOnly() };
    }
}
