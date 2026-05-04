using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

/// <summary>
/// Live-cluster node lifecycle operations that must execute against the active cluster runtime
/// instead of the bootstrap/config projection layer.
/// </summary>
public interface IStreamingAdminNodeLifecycleService
{
    /// <summary>
    /// Gracefully drains and removes a live node from the cluster.
    /// </summary>
    Task<OperationResult<NodeAdminResult>> DecommissionNodeAsync(string nodeId, CancellationToken ct = default);

    /// <summary>
    /// Gracefully restarts a live node while preserving its stable node identity.
    /// </summary>
    Task<OperationResult<NodeAdminResult>> RestartNodeAsync(string nodeId, CancellationToken ct = default);

    /// <summary>
    /// Triggers a cluster-wide rebalance while targeting the selected node's partition placement.
    /// </summary>
    Task<OperationResult<NodeAdminResult>> ReassignNodePartitionsAsync(string nodeId, CancellationToken ct = default);
}