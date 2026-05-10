using Beep.StreamingEvents.Web.Contracts.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.GeoReplication;

public sealed class GeoReplicationEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoadClusters(LoadClustersAction _, IDispatcher dispatcher)
    {
        var result = await client.ListRemoteClustersAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadClustersSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadClustersFailedAction(result.ErrorMessage ?? "Failed to load clusters"));
    }

    [EffectMethod]
    public async Task HandleRegister(RegisterClusterAction action, IDispatcher dispatcher)
    {
        var result = await client.RegisterClusterAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
        {
            dispatcher.Dispatch(new RegisterClusterSuccessAction(result.Value));
            dispatcher.Dispatch(new LoadClustersAction());
        }
        else
            dispatcher.Dispatch(new RegisterClusterFailedAction(result.ErrorMessage ?? "Failed to register cluster"));
    }

    [EffectMethod]
    public async Task HandleRemove(RemoveClusterAction action, IDispatcher dispatcher)
    {
        var result = await client.RemoveClusterAsync(action.ClusterId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new RemoveClusterSuccessAction(action.ClusterId));
        else
            dispatcher.Dispatch(new RemoveClusterFailedAction(result.ErrorMessage ?? "Failed to remove cluster"));
    }

    [EffectMethod]
    public async Task HandleLoadPolicies(LoadPoliciesAction _, IDispatcher dispatcher)
    {
        var result = await client.ListReplicationPoliciesAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadPoliciesSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadPoliciesFailedAction(result.ErrorMessage ?? "Failed to load policies"));
    }

    [EffectMethod]
    public async Task HandleCreatePolicy(CreatePolicyAction action, IDispatcher dispatcher)
    {
        var result = await client.CreateReplicationPolicyAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
        {
            dispatcher.Dispatch(new CreatePolicySuccessAction(result.Value));
            dispatcher.Dispatch(new LoadPoliciesAction());
        }
        else
            dispatcher.Dispatch(new CreatePolicyFailedAction(result.ErrorMessage ?? "Failed to create policy"));
    }

    [EffectMethod]
    public async Task HandleDeletePolicy(DeletePolicyAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteReplicationPolicyAsync(action.PolicyName).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeletePolicySuccessAction(action.PolicyName));
        else
            dispatcher.Dispatch(new DeletePolicyFailedAction(result.ErrorMessage ?? "Failed to delete policy"));
    }

    [EffectMethod]
    public async Task HandleLoadStatus(LoadPolicyStatusAction action, IDispatcher dispatcher)
    {
        var result = await client.GetReplicationStatusAsync(action.PolicyName).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadPolicyStatusSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadPolicyStatusFailedAction(result.ErrorMessage ?? "Failed to load policy status"));
    }

    [EffectMethod]
    public async Task HandlePause(PausePolicyAction action, IDispatcher dispatcher)
    {
        var result = await client.PauseReplicationAsync(action.PolicyName).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new PolicyActionSuccessAction(action.PolicyName));
            dispatcher.Dispatch(new LoadPoliciesAction());
        }
        else
            dispatcher.Dispatch(new PolicyActionFailedAction(result.ErrorMessage ?? "Failed to pause policy"));
    }

    [EffectMethod]
    public async Task HandleResume(ResumePolicyAction action, IDispatcher dispatcher)
    {
        var result = await client.ResumeReplicationAsync(action.PolicyName).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new PolicyActionSuccessAction(action.PolicyName));
            dispatcher.Dispatch(new LoadPoliciesAction());
        }
        else
            dispatcher.Dispatch(new PolicyActionFailedAction(result.ErrorMessage ?? "Failed to resume policy"));
    }
}
