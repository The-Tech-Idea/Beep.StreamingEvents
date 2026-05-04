using Fluxor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Store.Cluster;

public static class ClusterReducers
{
    // ── Cluster summary ────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadClusterAction))]
    public static ClusterState OnLoad(ClusterState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ClusterState OnLoadSuccess(ClusterState state, LoadClusterSuccessAction action) =>
        state with { IsLoading = false, Summary = action.Summary };

    [ReducerMethod]
    public static ClusterState OnLoadFailed(ClusterState state, LoadClusterFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    // ── Node list ──────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadNodesAction))]
    public static ClusterState OnLoadNodes(ClusterState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static ClusterState OnLoadNodesSuccess(ClusterState state, LoadNodesSuccessAction action) =>
        state with { IsLoading = false, Nodes = action.Nodes };

    [ReducerMethod]
    public static ClusterState OnLoadNodesFailed(ClusterState state, LoadNodesFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    // ── Register node ──────────────────────────────────────────────────────────
    [ReducerMethod(typeof(RegisterNodeAction))]
    public static ClusterState OnRegisterNode(ClusterState state) =>
        state with { IsWorking = true, WorkError = null };

    [ReducerMethod(typeof(RegisterNodeSuccessAction))]
    public static ClusterState OnRegisterNodeSuccess(ClusterState state) =>
        state with { IsWorking = false };

    [ReducerMethod]
    public static ClusterState OnRegisterNodeFailed(ClusterState state, RegisterNodeFailedAction action) =>
        state with { IsWorking = false, WorkError = action.Error };

    // ── Remove node ────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(RemoveNodeAction))]
    public static ClusterState OnRemoveNode(ClusterState state) =>
        state with { IsWorking = true, WorkError = null };

    [ReducerMethod]
    public static ClusterState OnRemoveNodeSuccess(ClusterState state, RemoveNodeSuccessAction action)
    {
        var updated = state.Nodes.Where(n => n.NodeId != action.NodeId).ToList();
        return state with { IsWorking = false, Nodes = updated };
    }

    [ReducerMethod]
    public static ClusterState OnRemoveNodeFailed(ClusterState state, RemoveNodeFailedAction action) =>
        state with { IsWorking = false, WorkError = action.Error };

    // ── Set node role ──────────────────────────────────────────────────────────
    [ReducerMethod(typeof(SetNodeRoleAction))]
    public static ClusterState OnSetNodeRole(ClusterState state) =>
        state with { IsWorking = true, WorkError = null };

    [ReducerMethod]
    public static ClusterState OnSetNodeRoleSuccess(ClusterState state, SetNodeRoleSuccessAction action)
    {
        var updated = state.Nodes
            .Select(n => n.NodeId == action.NodeId ? new NodeSummaryDto
            {
                NodeId                 = n.NodeId,
                Role                   = action.Role,
                Status                 = n.Status,
                Host                   = n.Host,
                Port                   = n.Port,
                Url                    = n.Url,
                Label                  = n.Label,
                LeaderUrl              = n.LeaderUrl,
                Uptime                 = n.Uptime,
                AssignedPartitionCount = n.AssignedPartitionCount,
                CpuPercent             = n.CpuPercent,
                MemoryPercent          = n.MemoryPercent,
            } : n)
            .ToList();
        return state with { IsWorking = false, Nodes = updated };
    }

    [ReducerMethod]
    public static ClusterState OnSetNodeRoleFailed(ClusterState state, SetNodeRoleFailedAction action) =>
        state with { IsWorking = false, WorkError = action.Error };

    // ── UI helpers ─────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(ClearClusterWorkErrorAction))]
    public static ClusterState OnClearWorkError(ClusterState state) =>
        state with { WorkError = null };

    // ── SignalR push: upsert node in live list ────────────────────────────────
    [ReducerMethod]
    public static ClusterState OnPushNodeStatus(ClusterState state, PushNodeStatusAction action)
    {
        var existing = state.LiveNodeStatuses.ToList();
        var idx = existing.FindIndex(n => n.NodeId == action.Status.NodeId);
        if (idx >= 0)
            existing[idx] = action.Status;
        else
            existing.Add(action.Status);

        // Also update the Summary's Nodes list if it exists, so Overview sees live status
        var updatedSummary = state.Summary;
        if (updatedSummary is not null)
        {
            var summaryNodes = updatedSummary.Nodes.ToList();
            var sIdx = summaryNodes.FindIndex(n => n.NodeId == action.Status.NodeId);
            if (sIdx >= 0)
            {
                var node = summaryNodes[sIdx];
                summaryNodes[sIdx] = node with { Status = action.Status.IsHealthy ? "Running" : "Degraded" };
                updatedSummary = updatedSummary with { Nodes = summaryNodes.AsReadOnly() };
            }
        }

        return state with { LiveNodeStatuses = existing.AsReadOnly(), Summary = updatedSummary };
    }
}
