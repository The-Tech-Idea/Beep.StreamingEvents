using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<ClusterConfigDto>> GetClusterConfigAsync(CancellationToken ct = default)
    {
        var selectionResult = await ResolveClusterConfigSelectionAsync(preferredSourceNodeId: null, ct).ConfigureAwait(false);
        if (!selectionResult.IsSuccess || selectionResult.Value is null)
            return OperationResult<ClusterConfigDto>.Fail(selectionResult.ErrorMessage ?? "Failed to retrieve cluster configuration.", selectionResult.StatusCode);

        return OperationResult<ClusterConfigDto>.Ok(MapClusterConfig(selectionResult.Value));
    }

    public async Task<OperationResult<ClusterConfigDto>> UpdateClusterConfigAsync(ClusterConfigUpdateDto config, CancellationToken ct = default)
    {
        if (_nodeAdminManager is null)
            return OperationResult<ClusterConfigDto>.Fail("Node admin manager not configured.", 501);

        var validationError = ValidateClusterConfigUpdate(config);
        if (validationError is not null)
            return OperationResult<ClusterConfigDto>.Fail(validationError, 400);

        var selectionResult = await ResolveClusterConfigSelectionAsync(config.SourceNodeId, ct).ConfigureAwait(false);
        if (!selectionResult.IsSuccess || selectionResult.Value is null)
            return OperationResult<ClusterConfigDto>.Fail(selectionResult.ErrorMessage ?? "Failed to resolve cluster configuration source.", selectionResult.StatusCode);

        var selection = selectionResult.Value;
        if (config.ReplicationFactor > selection.TargetNodes.Count)
        {
            return OperationResult<ClusterConfigDto>.Fail(
                $"Replication factor cannot exceed the {selection.TargetNodes.Count} managed node(s) currently associated with this cluster.",
                400);
        }

        if (config.DefaultTopicReplicationFactor > selection.TargetNodes.Count)
        {
            return OperationResult<ClusterConfigDto>.Fail(
                $"Default topic replication factor cannot exceed the {selection.TargetNodes.Count} managed node(s) currently associated with this cluster.",
                400);
        }

        var existingConfigs = new Dictionary<string, BeepStreamConfigFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in selection.TargetNodes)
        {
            var nodeConfig = await _nodeAdminManager.LoadNodeConfigAsync(node.NodeId, ct).ConfigureAwait(false);
            if (nodeConfig is null)
                return OperationResult<ClusterConfigDto>.NotFound($"Persisted config for node '{node.NodeId}' not found.");

            existingConfigs[node.NodeId] = nodeConfig;
        }

        foreach (var node in selection.TargetNodes)
        {
            var updatedConfig = existingConfigs[node.NodeId].Clone();
            ApplyClusterConfigUpdate(updatedConfig, node.NodeId, config);

            var saveResult = await _nodeAdminManager.SaveNodeConfigAsync(node.NodeId, updatedConfig, ct).ConfigureAwait(false);
            if (!saveResult.Success)
            {
                return OperationResult<ClusterConfigDto>.Fail(
                    saveResult.Error ?? $"Failed to save cluster configuration for node '{node.NodeId}'.",
                    400);
            }
        }

        var refreshedResult = await ResolveClusterConfigSelectionAsync(selection.SourceNode.NodeId, ct).ConfigureAwait(false);
        if (!refreshedResult.IsSuccess || refreshedResult.Value is null)
            return OperationResult<ClusterConfigDto>.Fail(refreshedResult.ErrorMessage ?? "Cluster configuration was saved but could not be reloaded.", refreshedResult.StatusCode);

        return OperationResult<ClusterConfigDto>.Ok(MapClusterConfig(refreshedResult.Value));
    }

    private async Task<OperationResult<ClusterConfigSelection>> ResolveClusterConfigSelectionAsync(string? preferredSourceNodeId, CancellationToken ct)
    {
        if (_nodeAdminManager is null)
            return OperationResult<ClusterConfigSelection>.Fail("Node admin manager not configured.", 501);

        IReadOnlyList<NodeSummaryDto> nodes;
        try
        {
            nodes = await _nodeAdminManager.GetNodeSummariesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to enumerate registered nodes");
            return OperationResult<ClusterConfigSelection>.Fail($"Failed to enumerate registered nodes: {ex.Message}", 500);
        }

        if (nodes.Count == 0)
            return OperationResult<ClusterConfigSelection>.NotFound("No registered cluster nodes were found.");

        // Fetch the broker controller ID directly — far cheaper than GetClusterSummaryAsync(),
        // which would trigger a second GetNodeSummariesAsync() call via EnrichWithRegistryAsync().
        string? controllerNodeId = null;
        string? brokerClusterId  = null;
        try
        {
            var info    = await _brokerAdminClient.DescribeClusterAsync(ct).ConfigureAwait(false);
            controllerNodeId = info.ControllerId.ToString();
            brokerClusterId  = info.ClusterId;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Broker unavailable while resolving cluster-config source; controller preference skipped");
        }

        var sourceNode = SelectClusterConfigSourceNode(nodes, preferredSourceNodeId, controllerNodeId);
        if (sourceNode is null)
            return OperationResult<ClusterConfigSelection>.NotFound("No controller or broker node is available to provide cluster configuration.");

        BeepStreamConfigFile? sourceConfig;
        try
        {
            sourceConfig = await _nodeAdminManager.LoadNodeConfigAsync(sourceNode.NodeId, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load persisted config for node {NodeId}", sourceNode.NodeId);
            return OperationResult<ClusterConfigSelection>.Fail($"Failed to load persisted config: {ex.Message}", 500);
        }

        if (sourceConfig is null)
            return OperationResult<ClusterConfigSelection>.NotFound($"Persisted config for node '{sourceNode.NodeId}' not found.");

        var effectiveClusterId = FirstNonEmpty(sourceConfig.GetString("cluster.id"), sourceNode.ClusterId, brokerClusterId);
        var targetNodes = GetTargetNodes(nodes, sourceNode.NodeId, effectiveClusterId);

        return OperationResult<ClusterConfigSelection>.Ok(new ClusterConfigSelection(null, nodes, targetNodes, sourceNode, sourceConfig, effectiveClusterId));
    }

    private static ClusterConfigDto MapClusterConfig(ClusterConfigSelection selection)
    {
        var config = selection.SourceConfig;
        var replicationFactor = config.GetInt("cluster.replication.factor", config.GetInt("replication.factor", selection.SourceNode.ReplicationFactor));
        var minInSyncReplicas = config.GetInt("replication.min.insync.replicas", 1);
        var defaultPartitionCount = GetDefaultPartitionCount(config);
        var defaultTopicReplicationFactor = GetDefaultTopicReplicationFactor(config, replicationFactor);
        var storageProvider = BeepStreamConfigFile.NormalizeProviderName(config.GetString("storage.provider") ?? config.GetString("storage.type"));

        return new ClusterConfigDto
        {
            ClusterId = FirstNonEmpty(config.GetString("cluster.id"), selection.EffectiveClusterId),
            SourceNodeId = selection.SourceNode.NodeId,
            SourceNodeRole = selection.SourceNode.Role,
            RegisteredNodeCount = selection.RegisteredNodes.Count,
            ManagedNodeCount = selection.TargetNodes.Count,
            ReplicationFactor = replicationFactor > 0 ? replicationFactor : 1,
            MinInSyncReplicas = minInSyncReplicas > 0 ? minInSyncReplicas : 1,
            EnableAutoFailover = config.GetBool("cluster.auto.failover", true),
            AllowUncleanLeaderElection = config.GetBool("replication.unclean.leader.election", false),
            DefaultPartitionCount = defaultPartitionCount,
            DefaultTopicReplicationFactor = defaultTopicReplicationFactor,
            DefaultTopicRetentionPeriod = GetDefaultTopicRetentionText(config),
            DefaultTopicIsCompacted = GetDefaultTopicIsCompacted(config),
            StorageFileSegmentMaxBytes = string.Equals(storageProvider, "file", StringComparison.OrdinalIgnoreCase)
                ? config.GetLong("storage.file.segment.max.bytes", 1_073_741_824)
                : null,
            StorageFileIndexInterval = string.Equals(storageProvider, "file", StringComparison.OrdinalIgnoreCase)
                ? config.GetInt("storage.file.index.interval", 4096)
                : null,
        };
    }

    private static void ApplyClusterConfigUpdate(BeepStreamConfigFile config, string nodeId, ClusterConfigUpdateDto update)
    {
        var clusterId = update.ClusterId!.Trim();
        if (!TryNormalizeTopicRetentionPeriod(update.DefaultTopicRetentionPeriod, out var normalizedTopicRetention, out _))
            normalizedTopicRetention = BeepStreamConfigFile.FormatDuration(TopicStorageConfig.Default.RetentionPeriod ?? TimeSpan.FromDays(7));

        config.SetNormalized("nodeId", nodeId);
        config.SetNormalized("cluster.id", clusterId);
        config.Set("cluster.enabled", true);
        config.Set("cluster.replication.factor", update.ReplicationFactor);
        config.Set("replication.factor", update.ReplicationFactor);
        config.Set("replication.min.insync.replicas", update.MinInSyncReplicas);
        config.Set("cluster.auto.failover", update.EnableAutoFailover);
        config.Set("replication.unclean.leader.election", update.AllowUncleanLeaderElection);
        config.Set("node.default.partition.count", update.DefaultPartitionCount);
        config.Set("node.topic.replication.factor", update.DefaultTopicReplicationFactor);
        config.Set("node.topic.retention.period", normalizedTopicRetention);
        config.Set("node.topic.compacted", update.DefaultTopicIsCompacted);

        if (update.StorageFileSegmentMaxBytes.HasValue)
            config.Set("storage.file.segment.max.bytes", update.StorageFileSegmentMaxBytes.Value);

        if (update.StorageFileIndexInterval.HasValue)
            config.Set("storage.file.index.interval", update.StorageFileIndexInterval.Value);
    }

    private static string? ValidateClusterConfigUpdate(ClusterConfigUpdateDto? update)
    {
        if (update is null)
            return "Cluster configuration is required.";

        if (string.IsNullOrWhiteSpace(update.ClusterId))
            return "Cluster name is required.";

        if (update.ReplicationFactor < 1)
            return "Replication factor must be at least 1.";

        if (update.MinInSyncReplicas < 1)
            return "Min in-sync replicas must be at least 1.";

        if (update.MinInSyncReplicas > update.ReplicationFactor)
            return "Min in-sync replicas cannot exceed the replication factor.";

        if (update.DefaultPartitionCount < 1)
            return "Default partition count must be at least 1.";

        if (update.DefaultTopicReplicationFactor < 1)
            return "Default topic replication factor must be at least 1.";

        if (!TryNormalizeTopicRetentionPeriod(update.DefaultTopicRetentionPeriod, out _, out var retentionError))
            return retentionError;

        if (update.StorageFileSegmentMaxBytes.HasValue && update.StorageFileSegmentMaxBytes.Value < 1)
            return "Storage file segment size must be at least 1 byte.";

        if (update.StorageFileIndexInterval.HasValue && update.StorageFileIndexInterval.Value < 1)
            return "Storage file index interval must be at least 1 byte.";

        if (update.StorageFileSegmentMaxBytes.HasValue &&
            update.StorageFileIndexInterval.HasValue &&
            update.StorageFileIndexInterval.Value > update.StorageFileSegmentMaxBytes.Value)
        {
            return "Storage file index interval cannot exceed the file segment size.";
        }

        return null;
    }

    private static int GetDefaultPartitionCount(BeepStreamConfigFile config)
    {
        var partitionCount = config.GetInt("node.default.partition.count", 4);
        return partitionCount > 0 ? partitionCount : 4;
    }

    private static int GetDefaultTopicReplicationFactor(BeepStreamConfigFile config, int clusterReplicationFactor)
    {
        var fallback = clusterReplicationFactor > 0
            ? clusterReplicationFactor
            : TopicStorageConfig.Default.ReplicationFactor;

        var replicationFactor = config.GetInt("node.topic.replication.factor", fallback);
        return replicationFactor > 0 ? replicationFactor : fallback;
    }

    private static TimeSpan? GetDefaultTopicRetentionPeriod(BeepStreamConfigFile config)
    {
        if (config.ContainsKey("node.topic.retention.period"))
            return config.GetTimeSpan("node.topic.retention.period");

        return TopicStorageConfig.Default.RetentionPeriod;
    }

    private static string GetDefaultTopicRetentionText(BeepStreamConfigFile config)
    {
        var retentionPeriod = GetDefaultTopicRetentionPeriod(config)
            ?? TopicStorageConfig.Default.RetentionPeriod
            ?? TimeSpan.FromDays(7);

        return BeepStreamConfigFile.FormatDuration(retentionPeriod);
    }

    private static bool GetDefaultTopicIsCompacted(BeepStreamConfigFile config)
        => config.GetBool("node.topic.compacted", TopicStorageConfig.Default.IsCompacted);

    private static bool TryNormalizeTopicRetentionPeriod(string? value, out string normalized, out string? error)
    {
        normalized = string.Empty;
        error = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "Default topic retention period is required.";
            return false;
        }

        try
        {
            var retentionPeriod = BeepStreamConfigFile.ParseDuration(value);
            if (retentionPeriod <= TimeSpan.Zero)
            {
                error = "Default topic retention period must be greater than zero.";
                return false;
            }

            normalized = BeepStreamConfigFile.FormatDuration(retentionPeriod);
            return true;
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static NodeSummaryDto? SelectClusterConfigSourceNode(
        IReadOnlyList<NodeSummaryDto> nodes,
        string? preferredSourceNodeId,
        string? leaderNodeId)
    {
        if (!string.IsNullOrWhiteSpace(preferredSourceNodeId))
        {
            var preferredNode = nodes.FirstOrDefault(node => string.Equals(node.NodeId, preferredSourceNodeId, StringComparison.OrdinalIgnoreCase));
            if (preferredNode is not null)
                return preferredNode;
        }

        if (!string.IsNullOrWhiteSpace(leaderNodeId))
        {
            var leaderNode = nodes.FirstOrDefault(node => string.Equals(node.NodeId, leaderNodeId, StringComparison.OrdinalIgnoreCase));
            if (leaderNode is not null)
                return leaderNode;
        }

        return nodes.FirstOrDefault(node => string.Equals(node.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase))
            ?? nodes.FirstOrDefault();
    }

    private static IReadOnlyList<NodeSummaryDto> GetTargetNodes(
        IReadOnlyList<NodeSummaryDto> nodes,
        string sourceNodeId,
        string? effectiveClusterId)
    {
        var targetNodes = !string.IsNullOrWhiteSpace(effectiveClusterId)
            ? nodes.Where(node => string.Equals(node.ClusterId, effectiveClusterId, StringComparison.OrdinalIgnoreCase)).ToList()
            : new List<NodeSummaryDto>();

        var sourceNode = nodes.FirstOrDefault(node => string.Equals(node.NodeId, sourceNodeId, StringComparison.OrdinalIgnoreCase));
        if (sourceNode is not null && !targetNodes.Any(node => string.Equals(node.NodeId, sourceNode.NodeId, StringComparison.OrdinalIgnoreCase)))
            targetNodes.Insert(0, sourceNode);

        if (targetNodes.Count == 0 && sourceNode is not null)
            targetNodes.Add(sourceNode);

        return targetNodes;
    }

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private sealed record ClusterConfigSelection(
        ClusterSummaryDto? Summary,
        IReadOnlyList<NodeSummaryDto> RegisteredNodes,
        IReadOnlyList<NodeSummaryDto> TargetNodes,
        NodeSummaryDto SourceNode,
        BeepStreamConfigFile SourceConfig,
        string? EffectiveClusterId);
}