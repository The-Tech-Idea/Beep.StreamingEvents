using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Messages;

public sealed class MessagesEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoad(LoadMessagesAction action, IDispatcher dispatcher)
    {
        var result = await client.GetMessagesAsync(action.TopicName, action.Filter).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadMessagesSuccessAction(result.Value, action.Append));
        else
            dispatcher.Dispatch(new LoadMessagesFailedAction(result.ErrorMessage ?? "Failed to load messages"));
    }

    [EffectMethod]
    public async Task HandleProduce(ProduceMessageAction action, IDispatcher dispatcher)
    {
        var result = await client.ProduceMessageAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new ProduceMessageSuccessAction());
        else
            dispatcher.Dispatch(new ProduceMessageFailedAction(result.ErrorMessage ?? "Failed to produce message"));
    }
}
