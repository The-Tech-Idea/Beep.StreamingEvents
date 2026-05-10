using Beep.StreamingEvents.Web.Contracts.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Query;

public sealed class QueryEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleExecute(ExecuteQueryAction action, IDispatcher dispatcher)
    {
        var result = await client.ExecuteQueryAsync(action.Ql).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new ExecuteQuerySuccessAction(result.Value));
        else
            dispatcher.Dispatch(new ExecuteQueryFailedAction(result.ErrorMessage ?? "Query execution failed"));
    }

    [EffectMethod]
    public async Task HandleExplain(ExplainQueryAction action, IDispatcher dispatcher)
    {
        var result = await client.ExplainQueryAsync(action.Ql).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new ExplainQuerySuccessAction(result.Value));
        else
            dispatcher.Dispatch(new ExplainQueryFailedAction(result.ErrorMessage ?? "Query explain failed"));
    }

    [EffectMethod]
    public async Task HandleLoadCQ(LoadContinuousQueriesAction _, IDispatcher dispatcher)
    {
        var result = await client.ListContinuousQueriesAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadContinuousQueriesSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadContinuousQueriesFailedAction(result.ErrorMessage ?? "Failed to load continuous queries"));
    }

    [EffectMethod]
    public async Task HandleDropCQ(DropContinuousQueryAction action, IDispatcher dispatcher)
    {
        var result = await client.DropContinuousQueryAsync(action.QueryId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DropContinuousQuerySuccessAction(action.QueryId));
        else
            dispatcher.Dispatch(new DropContinuousQueryFailedAction(result.ErrorMessage ?? "Failed to drop continuous query"));
    }
}
