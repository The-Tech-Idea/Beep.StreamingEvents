using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Tenants;

public static class TenantsReducers
{
    [ReducerMethod(typeof(LoadTenantsAction))]
    public static TenantsState OnLoad(TenantsState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static TenantsState OnLoadSuccess(TenantsState state, LoadTenantsSuccessAction action) =>
        state with { IsLoading = false, Items = action.Items };

    [ReducerMethod]
    public static TenantsState OnLoadFailed(TenantsState state, LoadTenantsFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(CreateTenantAction))]
    public static TenantsState OnCreate(TenantsState state) =>
        state with { IsSaving = true, Error = null };

    [ReducerMethod]
    public static TenantsState OnCreateSuccess(TenantsState state, CreateTenantSuccessAction action) =>
        state with { IsSaving = false, Selected = action.Tenant };

    [ReducerMethod]
    public static TenantsState OnCreateFailed(TenantsState state, CreateTenantFailedAction action) =>
        state with { IsSaving = false, Error = action.Error };

    [ReducerMethod(typeof(UpdateTenantAction))]
    public static TenantsState OnUpdate(TenantsState state) =>
        state with { IsSaving = true, Error = null };

    [ReducerMethod]
    public static TenantsState OnUpdateSuccess(TenantsState state, UpdateTenantSuccessAction action) =>
        state with { IsSaving = false, Selected = action.Tenant };

    [ReducerMethod]
    public static TenantsState OnUpdateFailed(TenantsState state, UpdateTenantFailedAction action) =>
        state with { IsSaving = false, Error = action.Error };

    [ReducerMethod]
    public static TenantsState OnDeleteFailed(TenantsState state, DeleteTenantFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static TenantsState OnSelect(TenantsState state, SelectTenantAction action) =>
        state with { Selected = action.Tenant };
}
