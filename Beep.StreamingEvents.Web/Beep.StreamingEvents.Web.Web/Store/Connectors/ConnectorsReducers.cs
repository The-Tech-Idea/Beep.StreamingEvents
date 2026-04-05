using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Connectors;

public static class ConnectorsReducers
{
    [ReducerMethod(typeof(LoadConnectorsAction))]
    public static ConnectorsState OnLoad(ConnectorsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ConnectorsState OnLoadSuccess(ConnectorsState state, LoadConnectorsSuccessAction action) =>
        state with { IsLoading = false, Items = action.Items };

    [ReducerMethod]
    public static ConnectorsState OnLoadFailed(ConnectorsState state, LoadConnectorsFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(LoadConnectorDetailAction))]
    public static ConnectorsState OnLoadDetail(ConnectorsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ConnectorsState OnLoadDetailSuccess(ConnectorsState state, LoadConnectorDetailSuccessAction action) =>
        state with { IsLoading = false, Selected = action.Connector };

    [ReducerMethod]
    public static ConnectorsState OnLoadDetailFailed(ConnectorsState state, LoadConnectorDetailFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(CreateConnectorAction))]
    public static ConnectorsState OnCreate(ConnectorsState state) =>
        state with { IsCreating = true, Error = null };

    [ReducerMethod]
    public static ConnectorsState OnCreateSuccess(ConnectorsState state, CreateConnectorSuccessAction action) =>
        state with { IsCreating = false, Selected = action.Connector };

    [ReducerMethod]
    public static ConnectorsState OnCreateFailed(ConnectorsState state, CreateConnectorFailedAction action) =>
        state with { IsCreating = false, Error = action.Error };

    [ReducerMethod(typeof(DeleteConnectorAction))]
    public static ConnectorsState OnDelete(ConnectorsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ConnectorsState OnDeleteSuccess(ConnectorsState state, DeleteConnectorSuccessAction action) =>
        state with { IsLoading = false, Items = state.Items?.Where(c => c.Name != action.Name).ToList() };

    [ReducerMethod]
    public static ConnectorsState OnDeleteFailed(ConnectorsState state, DeleteConnectorFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static ConnectorsState OnPauseSuccess(ConnectorsState state, PauseConnectorSuccessAction _) =>
        state with { Error = null };

    [ReducerMethod]
    public static ConnectorsState OnResumeSuccess(ConnectorsState state, ResumeConnectorSuccessAction _) =>
        state with { Error = null };

    [ReducerMethod]
    public static ConnectorsState OnRestartSuccess(ConnectorsState state, RestartConnectorSuccessAction _) =>
        state with { Error = null };

    [ReducerMethod]
    public static ConnectorsState OnActionFailed(ConnectorsState state, ConnectorActionFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod(typeof(LoadConnectorTypesAction))]
    public static ConnectorsState OnLoadTypes(ConnectorsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ConnectorsState OnLoadTypesSuccess(ConnectorsState state, LoadConnectorTypesSuccessAction action) =>
        state with { IsLoading = false, Types = action.Types };

    [ReducerMethod]
    public static ConnectorsState OnLoadTypesFailed(ConnectorsState state, LoadConnectorTypesFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };
}
