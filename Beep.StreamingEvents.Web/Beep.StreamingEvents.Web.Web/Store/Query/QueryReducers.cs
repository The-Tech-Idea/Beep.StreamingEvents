using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Query;

public static class QueryReducers
{
    // ── Execute ──────────────────────────────────────────────────────────────
    [ReducerMethod]
    public static QueryState OnExecute(QueryState state, ExecuteQueryAction _) =>
        state with { IsExecuting = true, Error = null, LastResult = null };

    [ReducerMethod]
    public static QueryState OnExecuteSuccess(QueryState state, ExecuteQuerySuccessAction action) =>
        state with { IsExecuting = false, LastResult = action.Result };

    [ReducerMethod]
    public static QueryState OnExecuteFailed(QueryState state, ExecuteQueryFailedAction action) =>
        state with { IsExecuting = false, Error = action.Error };

    // ── Explain ──────────────────────────────────────────────────────────────
    [ReducerMethod]
    public static QueryState OnExplain(QueryState state, ExplainQueryAction _) =>
        state with { IsExecuting = true, Error = null, LastPlan = null };

    [ReducerMethod]
    public static QueryState OnExplainSuccess(QueryState state, ExplainQuerySuccessAction action) =>
        state with { IsExecuting = false, LastPlan = action.Plan };

    [ReducerMethod]
    public static QueryState OnExplainFailed(QueryState state, ExplainQueryFailedAction action) =>
        state with { IsExecuting = false, Error = action.Error };

    // ── Continuous ───────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadContinuousQueriesAction))]
    public static QueryState OnLoadCQ(QueryState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static QueryState OnLoadCQSuccess(QueryState state, LoadContinuousQueriesSuccessAction action) =>
        state with { IsLoading = false, ContinuousQueries = action.Items };

    [ReducerMethod]
    public static QueryState OnLoadCQFailed(QueryState state, LoadContinuousQueriesFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static QueryState OnDropCQSuccess(QueryState state, DropContinuousQuerySuccessAction action) =>
        state with { ContinuousQueries = state.ContinuousQueries?.Where(q => q.QueryId != action.QueryId).ToList() };

    [ReducerMethod]
    public static QueryState OnDropCQFailed(QueryState state, DropContinuousQueryFailedAction action) =>
        state with { Error = action.Error };
}
