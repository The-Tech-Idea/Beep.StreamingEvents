using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
            return OperationResult<int>.Fail($"SeedTopics failed: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<NodeAdminResult>> AdminRegisterNodeAsync(NodeSpec spec, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeAdminResult>.Fail("NodeAdminManager not configured.", 503);

        var result = await _nodeAdminManager.RegisterNodeAsync(spec, ct).ConfigureAwait(false);
        return result.Success
            ? OperationResult<NodeAdminResult>.Ok(result)
            : OperationResult<NodeAdminResult>.Fail(result.Error ?? "RegisterNode failed.", 400);
    }

    public async Task<OperationResult<NodeAdminResult>> AdminRemoveNodeAsync(string nodeId, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeAdminResult>.Fail("NodeAdminManager not configured.", 503);

        var result = await _nodeAdminManager.RemoveNodeAsync(nodeId, ct: ct).ConfigureAwait(false);
        return result.Success
            ? OperationResult<NodeAdminResult>.Ok(result)
            : OperationResult<NodeAdminResult>.Fail(result.Error ?? "RemoveNode failed.", 400);
    }

    public async Task<OperationResult<NodeAdminResult>> AdminUpdateNodeAsync(string nodeId, NodeSpec spec, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeAdminResult>.Fail("NodeAdminManager not configured.", 503);

        var result = await _nodeAdminManager.UpdateNodeAsync(nodeId, spec, ct).ConfigureAwait(false);
        return result.Success
            ? OperationResult<NodeAdminResult>.Ok(result)
            : OperationResult<NodeAdminResult>.Fail(result.Error ?? "UpdateNode failed.", 400);
    }

    public async Task<OperationResult<NodeAdminResult>> AdminSetNodeRoleAsync(string nodeId, string role, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeAdminResult>.Fail("NodeAdminManager not configured.", 503);

        var result = await _nodeAdminManager.SetNodeRoleAsync(nodeId, role, ct).ConfigureAwait(false);
        return result.Success
            ? OperationResult<NodeAdminResult>.Ok(result)
            : OperationResult<NodeAdminResult>.Fail(result.Error ?? "SetNodeRole failed.", 400);
    }

    public async Task<OperationResult<NodeAdminResult>> AdminSetNodeStorageAsync(
        string nodeId,
        string provider,
        Dictionary<string, string> storageConfig,
        CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeAdminResult>.Fail("NodeAdminManager not configured.", 503);

        var result = await _nodeAdminManager.SetNodeStorageAsync(nodeId, provider, storageConfig, ct).ConfigureAwait(false);
        return result.Success
            ? OperationResult<NodeAdminResult>.Ok(result)
            : OperationResult<NodeAdminResult>.Fail(result.Error ?? "SetNodeStorage failed.", 400);
    }

    public async Task<OperationResult<NodeAdminResult>> AdminAssignNodeToClusterAsync(
        string nodeId,
        string[] seeds,
        int replicationFactor = 1,
        CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeAdminResult>.Fail("NodeAdminManager not configured.", 503);

        var result = await _nodeAdminManager.AssignNodeToClusterAsync(nodeId, seeds, replicationFactor, ct).ConfigureAwait(false);
        return result.Success
            ? OperationResult<NodeAdminResult>.Ok(result)
            : OperationResult<NodeAdminResult>.Fail(result.Error ?? "AssignNodeToCluster failed.", 400);
    }

    public async Task<OperationResult<NodeAdminResult>> AdminRemoveNodeFromClusterAsync(string nodeId, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeAdminResult>.Fail("NodeAdminManager not configured.", 503);

        var result = await _nodeAdminManager.RemoveNodeFromClusterAsync(nodeId, ct).ConfigureAwait(false);
        return result.Success
            ? OperationResult<NodeAdminResult>.Ok(result)
            : OperationResult<NodeAdminResult>.Fail(result.Error ?? "RemoveNodeFromCluster failed.", 400);
    }

    public async Task<OperationResult<NodeDiscoveryResult>> DiscoverNodesAsync(
        NodeDiscoveryRequest request,
        CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeDiscoveryResult>.Fail("NodeAdminManager not configured.", 503);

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
            return OperationResult<NodeDiscoveryResult>.Fail($"DiscoverNodes failed: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<IReadOnlyList<NodeAdminResult>>> AdminCreateClusterAsync(ClusterSpec spec, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<IReadOnlyList<NodeAdminResult>>.Fail("NodeAdminManager not configured.", 503);

        var results = await _nodeAdminManager.CreateClusterAsync(spec, ct).ConfigureAwait(false);
        return OperationResult<IReadOnlyList<NodeAdminResult>>.Ok(results);
    }

    public async Task<OperationResult<BeepStreamConfigFile?>> AdminGetNodeConfigAsync(string nodeId, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<BeepStreamConfigFile?>.Fail("NodeAdminManager not configured.", 503);

        if (string.IsNullOrWhiteSpace(nodeId))
            return OperationResult<BeepStreamConfigFile?>.Fail("nodeId is required.", 400);

        var node = _nodeAdminManager.GetNode(nodeId);
        if (node is null)
            return OperationResult<BeepStreamConfigFile?>.NotFound($"Node '{nodeId}' not found.");

        var config = await _nodeAdminManager.LoadNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
        return OperationResult<BeepStreamConfigFile?>.Ok(config);
    }

    public async Task<OperationResult<NodeAdminResult>> AdminSaveNodeConfigAsync(string nodeId, BeepStreamConfigFile config, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<NodeAdminResult>.Fail("NodeAdminManager not configured.", 503);

        if (string.IsNullOrWhiteSpace(nodeId))
            return OperationResult<NodeAdminResult>.Fail("nodeId is required.", 400);

        var node = _nodeAdminManager.GetNode(nodeId);
        if (node is null)
            return OperationResult<NodeAdminResult>.NotFound($"Node '{nodeId}' not found.");

        var result = await _nodeAdminManager.SaveNodeConfigAsync(nodeId, config, ct).ConfigureAwait(false);
        return result.Success
            ? OperationResult<NodeAdminResult>.Ok(result)
            : OperationResult<NodeAdminResult>.Fail(result.Error ?? "SaveNodeConfig failed.", 400);
    }
}
