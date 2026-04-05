using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Functions;

public static class FunctionsReducers
{
    [ReducerMethod(typeof(LoadFunctionsAction))]
    public static FunctionsState OnLoad(FunctionsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static FunctionsState OnLoadSuccess(FunctionsState state, LoadFunctionsSuccessAction action) =>
        state with { IsLoading = false, Items = action.Items };

    [ReducerMethod]
    public static FunctionsState OnLoadFailed(FunctionsState state, LoadFunctionsFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(LoadFunctionDetailAction))]
    public static FunctionsState OnLoadDetail(FunctionsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static FunctionsState OnLoadDetailSuccess(FunctionsState state, LoadFunctionDetailSuccessAction action) =>
        state with { IsLoading = false, Selected = action.Detail };

    [ReducerMethod]
    public static FunctionsState OnLoadDetailFailed(FunctionsState state, LoadFunctionDetailFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(DeployFunctionAction))]
    public static FunctionsState OnDeploy(FunctionsState state) =>
        state with { IsDeploying = true, Error = null };

    [ReducerMethod]
    public static FunctionsState OnDeploySuccess(FunctionsState state, DeployFunctionSuccessAction action) =>
        state with { IsDeploying = false, Selected = action.Detail };

    [ReducerMethod]
    public static FunctionsState OnDeployFailed(FunctionsState state, DeployFunctionFailedAction action) =>
        state with { IsDeploying = false, Error = action.Error };

    [ReducerMethod]
    public static FunctionsState OnStartFailed(FunctionsState state, StartFunctionFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static FunctionsState OnStopFailed(FunctionsState state, StopFunctionFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static FunctionsState OnPauseFailed(FunctionsState state, PauseFunctionFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static FunctionsState OnResumeFailed(FunctionsState state, ResumeFunctionFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static FunctionsState OnDeleteSuccess(FunctionsState state, DeleteFunctionSuccessAction action) =>
        state with { Items = state.Items?.Where(f => f.Name != action.Name).ToList() };

    [ReducerMethod]
    public static FunctionsState OnDeleteFailed(FunctionsState state, DeleteFunctionFailedAction action) =>
        state with { Error = action.Error };
}
