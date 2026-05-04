using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class NodeAdminManager
    {
        // ── INodeAdminManager: Query ──────────────────────────────────────

        /// <inheritdoc/>
        public IReadOnlyList<RemoteNodeInfo> GetAllNodes()
        {
            try
            {
                return _projectionStore.GetAllNodesAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to get all nodes");
                return Array.Empty<RemoteNodeInfo>();
            }
        }

        /// <inheritdoc/>
        public RemoteNodeInfo? GetNode(string nodeId)
        {
            try
            {
                return _projectionStore.GetNodeAsync(nodeId).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to get node {NodeId}", nodeId);
                return null;
            }
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<NodeSummaryDto>> GetNodeSummariesAsync(CancellationToken ct = default)
        {
            var registeredNodes = await _projectionStore.GetAllNodesAsync(ct).ConfigureAwait(false);
            var summaries = await Task.WhenAll(registeredNodes.Select(node => MapRegisteredNodeAsync(node, ct)))
                .ConfigureAwait(false);

            return summaries
                .OrderBy(node => string.IsNullOrWhiteSpace(node.Label) ? node.NodeId : node.Label,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private async Task<NodeSummaryDto> MapRegisteredNodeAsync(RemoteNodeInfo node, CancellationToken ct)
        {
            BeepStreamConfigFile? config = null;

            try
            {
                config = await LoadNodeConfigAsync(node.NodeId, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Failed to load persisted config for node {NodeId}; returning registry data only",
                    node.NodeId);
            }

            return MapRegisteredNode(node, config);
        }

        private static NodeSummaryDto MapRegisteredNode(RemoteNodeInfo node, BeepStreamConfigFile? config)
        {
            var host = node.Url;
            var port = 0;
            var url = node.Url ?? string.Empty;
            var storageProvider = config?.GetString("storage.provider", "memory") ?? "memory";
            var clusterSeeds = config?.GetStringList("cluster.seeds") ?? Array.Empty<string>();
            var replicationFactor = config?.GetInt("cluster.replication.factor", 1) ?? 1;

            if (Uri.TryCreate(node.Url, UriKind.Absolute, out var uri))
            {
                host = uri.Host;
                port = uri.Port;
                url = uri.GetLeftPart(UriPartial.Authority);
            }

            return new NodeSummaryDto
            {
                NodeId = node.NodeId,
                ClusterId = config?.GetString("cluster.id") ?? node.ClusterId,
                Role = node.RoleKind?.ToString() ?? (string.IsNullOrWhiteSpace(node.Role) ? "Unknown" : node.Role),
                Status = string.IsNullOrWhiteSpace(node.Status) ? "Unknown" : node.Status,
                Host = host ?? string.Empty,
                Port = port,
                Url = url,
                Label = node.Label,
                LeaderUrl = node.LeaderUrl,
                StorageProvider = storageProvider,
                ClusterSeedCount = clusterSeeds.Length,
                ReplicationFactor = replicationFactor,
                Uptime = node.Uptime == TimeSpan.Zero ? null : node.Uptime,
                AssignedPartitionCount = 0,
                CpuPercent = null,
                MemoryPercent = null,
            };
        }
    }
}