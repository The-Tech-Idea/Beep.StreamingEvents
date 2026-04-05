using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Schema;

public static class SchemaReducers
{
    [ReducerMethod(typeof(LoadSchemasAction))]
    public static SchemaState OnLoad(SchemaState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static SchemaState OnLoadSuccess(SchemaState state, LoadSchemasSuccessAction action) =>
        state with { IsLoading = false, Items = action.Items };

    [ReducerMethod]
    public static SchemaState OnLoadFailed(SchemaState state, LoadSchemasFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(LoadSchemaDetailAction))]
    public static SchemaState OnLoadDetail(SchemaState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static SchemaState OnLoadDetailSuccess(SchemaState state, LoadSchemaDetailSuccessAction action) =>
        state with { IsLoading = false, SelectedSchema = action.Schema };

    [ReducerMethod]
    public static SchemaState OnLoadDetailFailed(SchemaState state, LoadSchemaDetailFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(RegisterSchemaAction))]
    public static SchemaState OnRegister(SchemaState state) =>
        state with { IsRegistering = true, Error = null };

    [ReducerMethod]
    public static SchemaState OnRegisterSuccess(SchemaState state, RegisterSchemaSuccessAction action) =>
        state with { IsRegistering = false, SelectedSchema = action.Schema };

    [ReducerMethod]
    public static SchemaState OnRegisterFailed(SchemaState state, RegisterSchemaFailedAction action) =>
        state with { IsRegistering = false, Error = action.Error };

    [ReducerMethod]
    public static SchemaState OnDeleteFailed(SchemaState state, DeleteSchemaFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static SchemaState OnValidateSuccess(SchemaState state, ValidateSchemaSuccessAction action) =>
        state with { ValidationResult = action.Result };

    [ReducerMethod]
    public static SchemaState OnValidateFailed(SchemaState state, ValidateSchemaFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static SchemaState OnSelect(SchemaState state, SelectSchemaAction action) =>
        state with { SelectedSchema = action.Schema };

    // ── SignalR push: append compat alert, keep last 50 ──────────────────────
    [ReducerMethod]
    public static SchemaState OnPushCompatAlert(SchemaState state, PushSchemaCompatAlertAction action)
    {
        var alerts = state.CompatAlerts.Append(action.Alert).TakeLast(50).ToList().AsReadOnly();
        return state with { CompatAlerts = alerts };
    }
}
