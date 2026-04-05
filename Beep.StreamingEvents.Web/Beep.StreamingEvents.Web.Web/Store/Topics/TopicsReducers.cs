using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Topics;

public static class TopicsReducers
{
    [ReducerMethod(typeof(LoadTopicsAction))]
    public static TopicsState OnLoad(TopicsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static TopicsState OnLoadSuccess(TopicsState state, LoadTopicsSuccessAction action) =>
        state with { IsLoading = false, Items = action.Items };

    [ReducerMethod]
    public static TopicsState OnLoadFailed(TopicsState state, LoadTopicsFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(LoadTopicDetailAction))]
    public static TopicsState OnLoadDetail(TopicsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static TopicsState OnLoadDetailSuccess(TopicsState state, LoadTopicDetailSuccessAction action) =>
        state with { IsLoading = false, SelectedTopic = action.Topic };

    [ReducerMethod]
    public static TopicsState OnLoadDetailFailed(TopicsState state, LoadTopicDetailFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(CreateTopicAction))]
    public static TopicsState OnCreate(TopicsState state) =>
        state with { IsCreating = true, Error = null };

    [ReducerMethod]
    public static TopicsState OnCreateSuccess(TopicsState state, CreateTopicSuccessAction action) =>
        state with { IsCreating = false, SelectedTopic = action.Topic };

    [ReducerMethod]
    public static TopicsState OnCreateFailed(TopicsState state, CreateTopicFailedAction action) =>
        state with { IsCreating = false, Error = action.Error };

    [ReducerMethod(typeof(DeleteTopicAction))]
    public static TopicsState OnDelete(TopicsState state) =>
        state with { IsDeleting = true, Error = null };

    [ReducerMethod]
    public static TopicsState OnDeleteSuccess(TopicsState state, DeleteTopicSuccessAction action)
    {
        if (state.Items is null) return state;
        var updated = state.Items.Items.Where(t => t.Name != action.TopicName).ToList();
        var newItems = TheTechIdea.Beep.StreamandEvents.Admin.Dtos.PagedResult<TheTechIdea.Beep.StreamandEvents.Admin.Dtos.TopicSummaryDto>.From(
            updated, state.Items.TotalCount - 1, state.Items.Page, state.Items.PageSize);
        return state with { IsDeleting = false, Items = newItems };
    }

    [ReducerMethod]
    public static TopicsState OnDeleteFailed(TopicsState state, DeleteTopicFailedAction action) =>
        state with { IsDeleting = false, Error = action.Error };

    [ReducerMethod(typeof(UpdateTopicConfigAction))]
    public static TopicsState OnUpdateConfig(TopicsState state) =>
        state with { IsSavingConfig = true, Error = null };

    [ReducerMethod]
    public static TopicsState OnUpdateConfigSuccess(TopicsState state, UpdateTopicConfigSuccessAction action) =>
        state with { IsSavingConfig = false, SelectedTopic = action.Topic };

    [ReducerMethod]
    public static TopicsState OnUpdateConfigFailed(TopicsState state, UpdateTopicConfigFailedAction action) =>
        state with { IsSavingConfig = false, Error = action.Error };

    [ReducerMethod]
    public static TopicsState OnSelect(TopicsState state, SelectTopicAction action) =>
        state with { SelectedTopic = action.Topic };
}
