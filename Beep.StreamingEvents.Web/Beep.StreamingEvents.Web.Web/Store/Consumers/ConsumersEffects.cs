using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Consumers;

public sealed class ConsumersEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoad(LoadConsumersAction action, IDispatcher dispatcher)
    {
        var result = await client.GetConsumerGroupsAsync(action.Page, action.PageSize, action.Search, action.StateFilter).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadConsumersSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadConsumersFailedAction(result.ErrorMessage ?? "Failed to load consumer groups"));
    }

    [EffectMethod]
    public async Task HandleLoadDetail(LoadConsumerDetailAction action, IDispatcher dispatcher)
    {
        var detailTask = client.GetConsumerGroupDetailAsync(action.GroupId);
        var lagTask = client.GetConsumerGroupLagDetailAsync(action.GroupId);

        await Task.WhenAll(detailTask, lagTask).ConfigureAwait(false);

        var detailResult = await detailTask.ConfigureAwait(false);
        var lagResult = await lagTask.ConfigureAwait(false);

        if (detailResult.IsSuccess && detailResult.Value is not null)
        {
            var group = detailResult.Value;
            if (lagResult.IsSuccess && lagResult.Value is not null)
            {
                group = group with
                {
                    TotalLag = lagResult.Value.TotalLag,
                    PartitionLags = lagResult.Value.Partitions
                };
            }

            dispatcher.Dispatch(new LoadConsumerDetailSuccessAction(group));
        }
        else
            dispatcher.Dispatch(new LoadConsumerDetailFailedAction(detailResult.ErrorMessage ?? "Failed to load consumer group detail"));
    }

    [EffectMethod]
    public async Task HandleResetOffset(ResetOffsetAction action, IDispatcher dispatcher)
    {
        var result = await client.ResetOffsetAsync(action.GroupId, action.Vm).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new ResetOffsetSuccessAction(action.GroupId));
        else
            dispatcher.Dispatch(new ResetOffsetFailedAction(result.ErrorMessage ?? "Failed to reset offset"));
    }

    [EffectMethod]
    public async Task HandleDelete(DeleteConsumerGroupAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteConsumerGroupAsync(action.GroupId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteConsumerGroupSuccessAction(action.GroupId));
        else
            dispatcher.Dispatch(new DeleteConsumerGroupFailedAction(result.ErrorMessage ?? "Failed to delete consumer group"));
    }
}
