using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class JsonFileNodeRepository
    {
        /// <inheritdoc/>
        public string? GetNodeConfigPath(string nodeId)
            => Path.Combine(_configDirectory, $"beep-node-{nodeId}.json");

        /// <inheritdoc/>
        public async Task<NodeConfigRecord?> GetNodeConfigAsync(string nodeId, CancellationToken ct = default)
        {
            var path = GetNodeConfigPath(nodeId)!;
            if (!File.Exists(path)) return null;

            var config = await BeepStreamConfigFile.LoadJsonAsync(path, ct).ConfigureAwait(false);
            return config.ToNodeConfigRecord(nodeId);
        }

        /// <inheritdoc/>
        public async Task SaveNodeConfigAsync(string nodeId, NodeConfigRecord config,
            CancellationToken ct = default)
        {
            var path = GetNodeConfigPath(nodeId)!;
            var nodeConfig = BeepStreamConfigFile.FromNodeConfigRecord(config);
            if (string.IsNullOrWhiteSpace(nodeConfig.GetString("node.id")))
                nodeConfig.SetNormalized("nodeId", nodeId);

            await nodeConfig.SaveJsonAsync(path, ct).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task<bool> RemoveNodeConfigAsync(string nodeId, bool archive = false,
            CancellationToken ct = default)
        {
            var path = GetNodeConfigPath(nodeId)!;
            if (!File.Exists(path)) return Task.FromResult(false);

            if (archive)
                File.Move(path, path + ".bak", overwrite: true);
            else
                File.Delete(path);

            return Task.FromResult(true);
        }
    }
}