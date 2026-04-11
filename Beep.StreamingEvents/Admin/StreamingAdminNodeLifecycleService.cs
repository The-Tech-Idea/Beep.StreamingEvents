using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

/// <summary>
/// Bridges operator lifecycle requests onto the active <see cref="BeepStreamingCluster"/>.
/// </summary>
public sealed class StreamingAdminNodeLifecycleService : IStreamingAdminNodeLifecycleService
{
    private readonly BeepStreamingCluster _cluster;

    /// <summary>
    /// Creates a live-cluster lifecycle bridge over the supplied cluster runtime.
    /// </summary>
    public StreamingAdminNodeLifecycleService(BeepStreamingCluster cluster)
    {
        _cluster = cluster ?? throw new ArgumentNullException(nameof(cluster));
    }

    /// <inheritdoc />
    public async Task<OperationResult<NodeAdminResult>> DecommissionNodeAsync(string nodeId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nodeId))
            return OperationResult<NodeAdminResult>.Fail("nodeId is required.", 400);

        try
        {
            await _cluster.StartAsync(ct).ConfigureAwait(false);
            await _cluster.RemoveNodeAsync(nodeId, ct).ConfigureAwait(false);
            return OperationResult<NodeAdminResult>.Ok(NodeAdminResult.Ok(nodeId));
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult<NodeAdminResult>.NotFound(ex.Message);
        }
        catch (Exception ex)
        {
            return OperationResult<NodeAdminResult>.Fail($"Failed to decommission node: {ex.Message}", 500);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult<NodeAdminResult>> RestartNodeAsync(string nodeId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nodeId))
            return OperationResult<NodeAdminResult>.Fail("nodeId is required.", 400);

        try
        {
            await _cluster.StartAsync(ct).ConfigureAwait(false);
            var restarted = await _cluster.RestartNodeAsync(nodeId, ct).ConfigureAwait(false);
            return OperationResult<NodeAdminResult>.Ok(NodeAdminResult.Ok(restarted.NodeId));
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult<NodeAdminResult>.NotFound(ex.Message);
        }
        catch (Exception ex)
        {
            return OperationResult<NodeAdminResult>.Fail($"Failed to restart node: {ex.Message}", 500);
        }
    }
}