using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Topics;

public sealed class TopicsEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoad(LoadTopicsAction action, IDispatcher dispatcher)
    {
        var result = await client.GetTopicsAsync(action.Page, action.PageSize, action.Search).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadTopicsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadTopicsFailedAction(result.ErrorMessage ?? "Failed to load topics"));
    }

    [EffectMethod]
    public async Task HandleLoadDetail(LoadTopicDetailAction action, IDispatcher dispatcher)
    {
        var result = await client.GetTopicDetailAsync(action.TopicName).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadTopicDetailSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadTopicDetailFailedAction(result.ErrorMessage ?? "Failed to load topic detail"));
    }

    [EffectMethod]
    public async Task HandleCreate(CreateTopicAction action, IDispatcher dispatcher)
    {
        var result = await client.CreateTopicAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new CreateTopicSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new CreateTopicFailedAction(result.ErrorMessage ?? "Failed to create topic"));
    }

    [EffectMethod]
    public async Task HandleDelete(DeleteTopicAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteTopicAsync(action.TopicName).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteTopicSuccessAction(action.TopicName));
        else
            dispatcher.Dispatch(new DeleteTopicFailedAction(result.ErrorMessage ?? "Failed to delete topic"));
    }

    [EffectMethod]
    public async Task HandleUpdateConfig(UpdateTopicConfigAction action, IDispatcher dispatcher)
    {
        var result = await client.UpdateTopicConfigAsync(action.TopicName, action.Config).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new UpdateTopicConfigSuccessAction(new TheTechIdea.Beep.StreamandEvents.Admin.Dtos.TopicDetailDto
            {
                Name = action.TopicName,
                Config = new Dictionary<string, string>(action.Config)
            }));
        else
            dispatcher.Dispatch(new UpdateTopicConfigFailedAction(result.ErrorMessage ?? "Failed to update config"));
    }
}
