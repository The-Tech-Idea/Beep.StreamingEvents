using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class NodeAdminManager
    {
        // ── INodeAdminManager: Cluster management ─────────────────────────

        /// <inheritdoc/>
        public async Task<IReadOnlyList<NodeAdminResult>> CreateClusterAsync(ClusterSpec spec,
            CancellationToken ct = default)
        {
            if (spec is null) return new[] { NodeAdminResult.Fail("ClusterSpec cannot be null.") };
            if (spec.Nodes.Count == 0)
                return new[] { NodeAdminResult.Fail("ClusterSpec.Nodes must not be empty.") };

            var seeds = spec.Nodes
                .Where(node => !string.IsNullOrWhiteSpace(node.Url))
                .Select(node => node.Url!.TrimEnd('/'))
                .ToArray();

            var results = new List<NodeAdminResult>();
            foreach (var node in spec.Nodes)
            {
                ct.ThrowIfCancellationRequested();
                node.ClusterId = spec.ClusterId;
                node.ClusterSeeds = seeds;
                node.ReplicationFactor = spec.ReplicationFactor;
                results.Add(await RegisterNodeAsync(node, ct).ConfigureAwait(false));
            }

            return results;
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> AssignNodeToClusterAsync(string nodeId, string[] seeds,
            int replicationFactor = 1, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return NodeAdminResult.Fail("nodeId is required.");
            if (seeds is null || seeds.Length == 0)
                return NodeAdminResult.Fail("seeds must not be empty.", nodeId);

            try
            {
                var record = await _configStore.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false)
                    ?? new NodeConfigRecord { NodeId = nodeId };
                record.ClusterSeeds = string.Join(",", seeds);
                record.ReplicationFactor = replicationFactor;
                await _configStore.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> RemoveNodeFromClusterAsync(string nodeId,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return NodeAdminResult.Fail("nodeId is required.");

            try
            {
                var record = await _configStore.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
                if (record is null) return NodeAdminResult.Ok(nodeId);

                record.ClusterId = null;
                record.ClusterSeeds = null;
                record.ReplicationFactor = 1;
                await _configStore.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }
    }
}