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

    public Task<OperationResult<NodeAdminResult>> AdminDecommissionLiveNodeAsync(string nodeId, CancellationToken ct = default)
    {
        if (_nodeLifecycleService is null)
            return Task.FromResult(OperationResult<NodeAdminResult>.Fail("Live cluster node lifecycle is not configured.", 501));

        return _nodeLifecycleService.DecommissionNodeAsync(nodeId, ct);
    }

    public Task<OperationResult<NodeAdminResult>> AdminRestartLiveNodeAsync(string nodeId, CancellationToken ct = default)
    {
        if (_nodeLifecycleService is null)
            return Task.FromResult(OperationResult<NodeAdminResult>.Fail("Live cluster node lifecycle is not configured.", 501));

        return _nodeLifecycleService.RestartNodeAsync(nodeId, ct);
    }

    public Task<OperationResult<NodeAdminResult>> AdminReassignNodePartitionsAsync(string nodeId, CancellationToken ct = default)
    {
        if (_nodeLifecycleService is null)
            return Task.FromResult(OperationResult<NodeAdminResult>.Fail("Live cluster node lifecycle is not configured.", 501));

        return _nodeLifecycleService.ReassignNodePartitionsAsync(nodeId, ct);
    }
}