using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

// ── Phase B4 – Node Administration ──────────────────────────────────────────

public sealed partial class StreamingAdminService
{
    /// <summary>
    /// Ensures each of the given topic names exists using the shared bootstrap path.
    /// Known demo topics resolve through the canonical demo descriptors; arbitrary
    /// names fall back to generic admin-owned descriptors. When the current runtime
    /// exposes topic registration, this method registers and ensures topics there;
    /// otherwise it provisions directly through the storage provider.
    /// </summary>
    public async Task<OperationResult<int>> SeedTopicsAsync(
        IEnumerable<string> topics,
        int partitionCount = 1,
        CancellationToken ct = default)
    {
        if (topics is null || !topics.Any())
            return OperationResult<int>.Ok(0);

        try
        {
            var descriptors = DemoTopicBootstrapper.CreateDescriptors(topics, partitionCount, "admin-provisioning");
            var runtime = _runtimeReadModel as IStreamTopicBootstrapRuntime;
            var created = await DemoTopicBootstrapper.ProvisionTopicsAsync(
                _storageProvider,
                descriptors,
                runtime,
                ct).ConfigureAwait(false);

            return OperationResult<int>.Ok(created);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to seed topics");
            return OperationResult<int>.Fail($"Failed to seed topics: {ex.Message}", 500);
        }
    }

    // Returns the "not configured" error when _nodeAdminManager is null; null when available.
    private OperationResult<T>? NodeManagerNotConfigured<T>() =>
        _nodeAdminManager is null
            ? OperationResult<T>.Fail("Node admin manager not configured.", 501)
            : null;

    // Maps a NodeAdminResult to the canonical OperationResult shape.
    private static OperationResult<NodeAdminResult> NodeResult(NodeAdminResult r, string fallbackError) =>
        r.Success ? OperationResult<NodeAdminResult>.Ok(r) : OperationResult<NodeAdminResult>.Fail(r.Error ?? fallbackError, 400);

    public async Task<OperationResult<NodeAdminResult>> AdminRegisterNodeAsync(NodeSpec spec, CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeAdminResult>() is { } err) return err;
        return NodeResult(await _nodeAdminManager!.RegisterNodeAsync(spec, ct).ConfigureAwait(false), "Failed to register node.");
    }

    public async Task<OperationResult<NodeAdminResult>> AdminRemoveNodeAsync(string nodeId, CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeAdminResult>() is { } err) return err;
        return NodeResult(await _nodeAdminManager!.RemoveNodeAsync(nodeId, ct: ct).ConfigureAwait(false), "Failed to remove node.");
    }

    public async Task<OperationResult<NodeAdminResult>> AdminUpdateNodeAsync(string nodeId, NodeSpec spec, CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeAdminResult>() is { } err) return err;
        return NodeResult(await _nodeAdminManager!.UpdateNodeAsync(nodeId, spec, ct).ConfigureAwait(false), "Failed to update node.");
    }

    public async Task<OperationResult<NodeAdminResult>> AdminSetNodeRoleAsync(string nodeId, string role, CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeAdminResult>() is { } err) return err;
        return NodeResult(await _nodeAdminManager!.SetNodeRoleAsync(nodeId, role, ct).ConfigureAwait(false), "Failed to set node role.");
    }

    public async Task<OperationResult<NodeAdminResult>> AdminSetNodeStorageAsync(
        string nodeId,
        string provider,
        Dictionary<string, string> storageConfig,
        CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeAdminResult>() is { } err) return err;
        return NodeResult(await _nodeAdminManager!.SetNodeStorageAsync(nodeId, provider, storageConfig, ct).ConfigureAwait(false), "Failed to set node storage.");
    }

    public async Task<OperationResult<NodeAdminResult>> AdminAssignNodeToClusterAsync(
        string nodeId,
        string[] seeds,
        int replicationFactor = 1,
        CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeAdminResult>() is { } err) return err;
        return NodeResult(await _nodeAdminManager!.AssignNodeToClusterAsync(nodeId, seeds, replicationFactor, ct).ConfigureAwait(false), "Failed to assign node to cluster.");
    }

    public async Task<OperationResult<NodeAdminResult>> AdminRemoveNodeFromClusterAsync(string nodeId, CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeAdminResult>() is { } err) return err;
        return NodeResult(await _nodeAdminManager!.RemoveNodeFromClusterAsync(nodeId, ct).ConfigureAwait(false), "Failed to remove node from cluster.");
    }

    public async Task<OperationResult<NodeDiscoveryResult>> DiscoverNodesAsync(
        NodeDiscoveryRequest request,
        CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeDiscoveryResult>() is { } err) return err;

        try
        {
            var result = await _nodeAdminManager.DiscoverNodesAsync(request, ct).ConfigureAwait(false);
            return OperationResult<NodeDiscoveryResult>.Ok(result);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return OperationResult<NodeDiscoveryResult>.Fail(ex.Message, 400);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to discover nodes");
            return OperationResult<NodeDiscoveryResult>.Fail($"Failed to discover nodes: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<IReadOnlyList<NodeAdminResult>>> AdminCreateClusterAsync(ClusterSpec spec, CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<IReadOnlyList<NodeAdminResult>>() is { } err) return err;
        var results = await _nodeAdminManager!.CreateClusterAsync(spec, ct).ConfigureAwait(false);
        return OperationResult<IReadOnlyList<NodeAdminResult>>.Ok(results);
    }

    public async Task<OperationResult<BeepStreamConfigFile?>> AdminGetNodeConfigAsync(string nodeId, CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<BeepStreamConfigFile?>() is { } err) return err;

        if (string.IsNullOrWhiteSpace(nodeId))
            return OperationResult<BeepStreamConfigFile?>.Fail("NodeId is required.", 400);

        var node = _nodeAdminManager!.GetNode(nodeId);
        if (node is null)
            return OperationResult<BeepStreamConfigFile?>.NotFound($"Node '{nodeId}' not found.");

        var config = await _nodeAdminManager.LoadNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
        return OperationResult<BeepStreamConfigFile?>.Ok(config);
    }

    public async Task<OperationResult<NodeAdminResult>> AdminSaveNodeConfigAsync(string nodeId, BeepStreamConfigFile config, CancellationToken ct = default)
    {
        if (NodeManagerNotConfigured<NodeAdminResult>() is { } err) return err;

        if (string.IsNullOrWhiteSpace(nodeId))
            return OperationResult<NodeAdminResult>.Fail("NodeId is required.", 400);

        var node = _nodeAdminManager!.GetNode(nodeId);
        if (node is null)
            return OperationResult<NodeAdminResult>.NotFound($"Node '{nodeId}' not found.");

        return NodeResult(await _nodeAdminManager.SaveNodeConfigAsync(nodeId, config, ct).ConfigureAwait(false), "Failed to save node config.");
    }
}
