using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.GeoReplication;

public static class GeoReplicationReducers
{
    // ── Clusters ────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadClustersAction))]
    public static GeoReplicationState OnLoadClusters(GeoReplicationState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static GeoReplicationState OnLoadClustersSuccess(GeoReplicationState state, LoadClustersSuccessAction action) =>
        state with { IsLoading = false, Clusters = action.Clusters };

    [ReducerMethod]
    public static GeoReplicationState OnLoadClustersFailed(GeoReplicationState state, LoadClustersFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(RegisterClusterAction))]
    public static GeoReplicationState OnRegister(GeoReplicationState state) =>
        state with { IsCreating = true, Error = null };

    [ReducerMethod]
    public static GeoReplicationState OnRegisterSuccess(GeoReplicationState state, RegisterClusterSuccessAction _) =>
        state with { IsCreating = false };

    [ReducerMethod]
    public static GeoReplicationState OnRegisterFailed(GeoReplicationState state, RegisterClusterFailedAction action) =>
        state with { IsCreating = false, Error = action.Error };

    [ReducerMethod]
    public static GeoReplicationState OnRemoveSuccess(GeoReplicationState state, RemoveClusterSuccessAction action) =>
        state with { Clusters = state.Clusters?.Where(c => c.ClusterId != action.ClusterId).ToList() };

    [ReducerMethod]
    public static GeoReplicationState OnRemoveFailed(GeoReplicationState state, RemoveClusterFailedAction action) =>
        state with { Error = action.Error };

    // ── Policies ────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadPoliciesAction))]
    public static GeoReplicationState OnLoadPolicies(GeoReplicationState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static GeoReplicationState OnLoadPoliciesSuccess(GeoReplicationState state, LoadPoliciesSuccessAction action) =>
        state with { IsLoading = false, Policies = action.Policies };

    [ReducerMethod]
    public static GeoReplicationState OnLoadPoliciesFailed(GeoReplicationState state, LoadPoliciesFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(CreatePolicyAction))]
    public static GeoReplicationState OnCreatePolicy(GeoReplicationState state) =>
        state with { IsCreating = true, Error = null };

    [ReducerMethod]
    public static GeoReplicationState OnCreatePolicySuccess(GeoReplicationState state, CreatePolicySuccessAction _) =>
        state with { IsCreating = false };

    [ReducerMethod]
    public static GeoReplicationState OnCreatePolicyFailed(GeoReplicationState state, CreatePolicyFailedAction action) =>
        state with { IsCreating = false, Error = action.Error };

    [ReducerMethod]
    public static GeoReplicationState OnDeletePolicySuccess(GeoReplicationState state, DeletePolicySuccessAction action) =>
        state with { Policies = state.Policies?.Where(p => p.PolicyName != action.PolicyName).ToList() };

    [ReducerMethod]
    public static GeoReplicationState OnDeletePolicyFailed(GeoReplicationState state, DeletePolicyFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod(typeof(LoadPolicyStatusAction))]
    public static GeoReplicationState OnLoadStatus(GeoReplicationState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static GeoReplicationState OnLoadStatusSuccess(GeoReplicationState state, LoadPolicyStatusSuccessAction action) =>
        state with { IsLoading = false, SelectedPolicyStatus = action.Status };

    [ReducerMethod]
    public static GeoReplicationState OnLoadStatusFailed(GeoReplicationState state, LoadPolicyStatusFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static GeoReplicationState OnPolicyActionSuccess(GeoReplicationState state, PolicyActionSuccessAction _) =>
        state with { Error = null };

    [ReducerMethod]
    public static GeoReplicationState OnPolicyActionFailed(GeoReplicationState state, PolicyActionFailedAction action) =>
        state with { Error = action.Error };
}
