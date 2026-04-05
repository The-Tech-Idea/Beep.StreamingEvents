using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Messages;

public static class MessagesReducers
{
    [ReducerMethod(typeof(LoadMessagesAction))]
    public static MessagesState OnLoad(MessagesState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static MessagesState OnLoadSuccess(MessagesState state, LoadMessagesSuccessAction action) =>
        state with { IsLoading = false, Items = action.Items };

    [ReducerMethod]
    public static MessagesState OnLoadFailed(MessagesState state, LoadMessagesFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(ProduceMessageAction))]
    public static MessagesState OnProduce(MessagesState state) =>
        state with { Error = null };

    [ReducerMethod]
    public static MessagesState OnProduceFailed(MessagesState state, ProduceMessageFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static MessagesState OnSetFilter(MessagesState state, SetMessageFilterAction action) =>
        state with { Filter = action.Filter };

    [ReducerMethod]
    public static MessagesState OnSetTailing(MessagesState state, SetTailingAction action) =>
        state with { IsTailing = action.IsTailing };
}
