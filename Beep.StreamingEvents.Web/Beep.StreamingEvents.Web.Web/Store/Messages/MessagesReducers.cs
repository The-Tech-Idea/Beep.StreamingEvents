using System.Linq;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Messages;

public static class MessagesReducers
{
    [ReducerMethod]
    public static MessagesState OnLoad(MessagesState state, LoadMessagesAction action) =>
        state with { IsLoading = true, Error = null, Filter = action.Filter };

    [ReducerMethod]
    public static MessagesState OnLoadSuccess(MessagesState state, LoadMessagesSuccessAction action)
    {
        if (!action.Append || state.Items is null)
            return state with { IsLoading = false, Items = action.Items };

        var merged = state.Items.Items
            .Concat(action.Items.Items)
            .GroupBy(message => message.Offset)
            .Select(group => group.Last())
            .OrderBy(message => message.Offset)
            .ToList();

        return state with
        {
            IsLoading = false,
            Items = PagedResult<MessageDto>.From(merged, merged.Count, 1, Math.Max(state.Items.PageSize, action.Items.PageSize))
        };
    }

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
