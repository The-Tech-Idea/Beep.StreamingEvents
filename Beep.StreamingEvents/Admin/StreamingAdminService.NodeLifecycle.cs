using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    private IStreamingAdminNodeLifecycleService? _nodeLifecycleService;

    /// <summary>
    /// Sets the optional live-cluster node lifecycle service for graceful restart and decommission operations.
    /// </summary>
    public void SetNodeLifecycleService(IStreamingAdminNodeLifecycleService service)
        => _nodeLifecycleService = service;

    // Returns the "not configured" error task when _nodeLifecycleService is null; null when available.
    private Task<OperationResult<NodeAdminResult>>? LifecycleNotConfigured()
        => _nodeLifecycleService is null
            ? Task.FromResult(OperationResult<NodeAdminResult>.Fail("Live cluster node lifecycle not configured.", 501))
            : null;

    public Task<OperationResult<NodeAdminResult>> AdminDecommissionLiveNodeAsync(string nodeId, CancellationToken ct = default)
        => LifecycleNotConfigured() ?? _nodeLifecycleService!.DecommissionNodeAsync(nodeId, ct);

    public Task<OperationResult<NodeAdminResult>> AdminRestartLiveNodeAsync(string nodeId, CancellationToken ct = default)
        => LifecycleNotConfigured() ?? _nodeLifecycleService!.RestartNodeAsync(nodeId, ct);

    public Task<OperationResult<NodeAdminResult>> AdminReassignNodePartitionsAsync(string nodeId, CancellationToken ct = default)
        => LifecycleNotConfigured() ?? _nodeLifecycleService!.ReassignNodePartitionsAsync(nodeId, ct);
}