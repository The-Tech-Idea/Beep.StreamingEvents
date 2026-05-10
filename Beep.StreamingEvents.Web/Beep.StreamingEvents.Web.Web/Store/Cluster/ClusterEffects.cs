using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Store.SignalRConnection;
using Fluxor;
using Microsoft.AspNetCore.SignalR.Client;

namespace Beep.StreamingEvents.Web.Web.Store.Cluster;

public sealed class ClusterEffects(IStreamingAdminClient client)
{
    private static readonly TimeSpan ConnectedRefreshThrottle = TimeSpan.FromSeconds(2);
    private DateTime _lastConnectedRefreshUtc = DateTime.MinValue;

    // ── Summary ────────────────────────────────────────────────────────────────
    [EffectMethod(typeof(LoadClusterAction))]
    public async Task HandleLoad(IDispatcher dispatcher)
    {
        var result = await client.GetClusterSummaryAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadClusterSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadClusterFailedAction(result.ErrorMessage ?? "Failed to load cluster"));
    }

    [EffectMethod]
    public Task HandleConnectionStateChanged(ConnectionStateChangedAction action, IDispatcher dispatcher)
    {
        if (action.State != HubConnectionState.Connected)
            return Task.CompletedTask;

        var now = DateTime.UtcNow;
        if (now - _lastConnectedRefreshUtc < ConnectedRefreshThrottle)
            return Task.CompletedTask;

        _lastConnectedRefreshUtc = now;
        dispatcher.Dispatch(new LoadClusterAction());
        return Task.CompletedTask;
    }

    // ── Node list ──────────────────────────────────────────────────────────────
    [EffectMethod(typeof(LoadNodesAction))]
    public async Task HandleLoadNodes(IDispatcher dispatcher)
    {
        var result = await client.GetNodesAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadNodesSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadNodesFailedAction(result.ErrorMessage ?? "Failed to load nodes"));
    }

    // ── Register node ──────────────────────────────────────────────────────────
    [EffectMethod]
    public async Task HandleRegisterNode(RegisterNodeAction action, IDispatcher dispatcher)
    {
        var result = await client.AdminRegisterNodeAsync(action.Spec).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new RegisterNodeSuccessAction());
            dispatcher.Dispatch(new LoadNodesAction());
        }
        else
        {
            dispatcher.Dispatch(new RegisterNodeFailedAction(result.ErrorMessage ?? "Failed to register node"));
        }
    }

    // ── Remove node ────────────────────────────────────────────────────────────
    [EffectMethod]
    public async Task HandleRemoveNode(RemoveNodeAction action, IDispatcher dispatcher)
    {
        var result = await client.AdminDecommissionLiveNodeAsync(action.NodeId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new RemoveNodeSuccessAction(action.NodeId));
        else
            dispatcher.Dispatch(new RemoveNodeFailedAction(result.ErrorMessage ?? "Failed to remove node"));
    }

    // ── Set node role ──────────────────────────────────────────────────────────
    [EffectMethod]
    public async Task HandleSetNodeRole(SetNodeRoleAction action, IDispatcher dispatcher)
    {
        var result = await client.AdminSetNodeRoleAsync(action.NodeId, action.Role).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new SetNodeRoleSuccessAction(action.NodeId, action.Role));
        else
            dispatcher.Dispatch(new SetNodeRoleFailedAction(result.ErrorMessage ?? "Failed to set role"));
    }
}
