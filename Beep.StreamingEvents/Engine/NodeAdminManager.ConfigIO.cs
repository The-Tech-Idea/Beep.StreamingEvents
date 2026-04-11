using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class NodeAdminManager
    {
        // ── INodeAdminManager: Diagnostics ────────────────────────────────

        /// <inheritdoc/>
        public string GetConfigFilePath(string nodeId)
            => _configStore.GetNodeConfigPath(nodeId) ?? $"(db:{nodeId})";

        // ── INodeAdminManager: Config I/O ─────────────────────────────────

        /// <inheritdoc/>
        public async Task<NodeAdminResult> SaveNodeConfigAsync(string nodeId,
            BeepStreamConfigFile config,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
                return NodeAdminResult.Fail("nodeId is required.");
            if (config is null)
                return NodeAdminResult.Fail("config is required.", nodeId);

            try
            {
                var existingNode = await _projectionStore.GetNodeAsync(nodeId, ct).ConfigureAwait(false);
                if (existingNode is null)
                    return NodeAdminResult.Fail($"Node '{nodeId}' not found.", nodeId);

                var record = config.ToNodeConfigRecord(nodeId);
                record.NodeId = nodeId;
                await _configStore.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (System.Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<BeepStreamConfigFile?> LoadNodeConfigAsync(string nodeId,
            CancellationToken ct = default)
        {
            var record = await _configStore.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
            return record is null ? null : RecordToConfigFile(record);
        }

        private static BeepStreamConfigFile RecordToConfigFile(NodeConfigRecord record)
            => BeepStreamConfigFile.FromNodeConfigRecord(record);
    }
}