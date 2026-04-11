using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class NodeAdminManager
    {
        // ── INodeAdminManager: Node lifecycle ─────────────────────────────

        /// <inheritdoc/>
        public async Task<NodeAdminResult> RegisterNodeAsync(NodeSpec spec,
            CancellationToken ct = default)
        {
            if (spec is null) return NodeAdminResult.Fail("NodeSpec cannot be null.");
            if (string.IsNullOrWhiteSpace(spec.NodeId))
                return NodeAdminResult.Fail("NodeSpec.NodeId is required.");
            if (TryNormalizeRole(spec.Role, "NodeSpec.Role", out var normalizedRole, out var roleError))
                spec.Role = normalizedRole;
            else
                return NodeAdminResult.Fail(roleError!, spec.NodeId);

            try
            {
                await _configStore.SaveNodeConfigAsync(spec.NodeId, SpecToRecord(spec), ct)
                                  .ConfigureAwait(false);
                await _projectionStore.UpsertNodeAsync(SpecToRegistryEntry(spec), ct)
                                  .ConfigureAwait(false);
                return NodeAdminResult.Ok(spec.NodeId, GetConfigFilePath(spec.NodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, spec.NodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> RemoveNodeAsync(string nodeId,
            bool deleteConfigFile = false, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
                return NodeAdminResult.Fail("nodeId is required.");

            try
            {
                await _projectionStore.RemoveNodeAsync(nodeId, ct).ConfigureAwait(false);
                await _configStore.RemoveNodeConfigAsync(nodeId, archive: !deleteConfigFile, ct)
                                  .ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId);
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> UpdateNodeAsync(string nodeId, NodeSpec spec,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
                return NodeAdminResult.Fail("nodeId is required.");
            if (spec is null)
                return NodeAdminResult.Fail("NodeSpec cannot be null.", nodeId);

            spec.NodeId = nodeId;
            if (TryNormalizeRole(spec.Role, "NodeSpec.Role", out var normalizedRole, out var roleError))
                spec.Role = normalizedRole;
            else
                return NodeAdminResult.Fail(roleError!, nodeId);

            try
            {
                var existing = await _configStore.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
                var merged = MergeRecord(existing, spec);
                await _configStore.SaveNodeConfigAsync(nodeId, merged, ct).ConfigureAwait(false);
                await _projectionStore.UpsertNodeAsync(SpecToRegistryEntry(spec), ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> SetNodeRoleAsync(string nodeId, string role,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return NodeAdminResult.Fail("nodeId is required.");
            if (!TryNormalizeRole(role, "role", out var normalizedRole, out var roleError))
                return NodeAdminResult.Fail(roleError!, nodeId);

            try
            {
                var record = await _configStore.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false)
                    ?? new NodeConfigRecord { NodeId = nodeId };
                record.Role = normalizedRole;
                await _configStore.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);

                var existing = await _projectionStore.GetNodeAsync(nodeId, ct).ConfigureAwait(false);
                if (existing != null)
                {
                    await _projectionStore.UpsertNodeAsync(new RemoteNodeInfo
                    {
                        NodeId = existing.NodeId,
                        ClusterId = existing.ClusterId,
                        Url = existing.Url,
                        Role = normalizedRole,
                        LeaderUrl = existing.LeaderUrl,
                        Label = existing.Label,
                        Status = existing.Status,
                        TopicCount = existing.TopicCount,
                        Uptime = existing.Uptime,
                        Version = existing.Version,
                        LastProbed = existing.LastProbed,
                        RegisteredAt = existing.RegisteredAt,
                    }, ct).ConfigureAwait(false);
                }

                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> SetNodeStorageAsync(
            string nodeId,
            string provider,
            Dictionary<string, string> storageConfig,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return NodeAdminResult.Fail("nodeId is required.");
            if (string.IsNullOrWhiteSpace(provider)) return NodeAdminResult.Fail("provider is required.", nodeId);

            try
            {
                var record = await _configStore.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false)
                    ?? new NodeConfigRecord { NodeId = nodeId };
                record.StorageProvider = provider;
                ApplyStorageConfig(record, provider, storageConfig);
                await _configStore.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        private static bool TryNormalizeRole(
            string? role,
            string fieldName,
            out string normalizedRole,
            out string? error)
        {
            normalizedRole = string.Empty;

            if (string.IsNullOrWhiteSpace(role))
            {
                error = $"{fieldName} is required.";
                return false;
            }

            if (!NodeRoleText.TryParse(role, out var parsedRole))
            {
                error = $"{fieldName} must be one of {NodeRoleText.DescribeAllowedValues()}.";
                return false;
            }

            normalizedRole = parsedRole.ToString();
            error = null;
            return true;
        }
    }
}