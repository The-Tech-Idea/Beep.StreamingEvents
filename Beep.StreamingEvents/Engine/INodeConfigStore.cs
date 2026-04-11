using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Persistence contract for per-node configuration records.
    /// This store owns the durable config shape behind node JSON files or database rows.
    /// </summary>
    public interface INodeConfigStore
    {
        /// <summary>
        /// Returns the typed config record for <paramref name="nodeId"/>, or
        /// <see langword="null"/> if no config has been saved for that node.
        /// </summary>
        Task<NodeConfigRecord?> GetNodeConfigAsync(string nodeId, CancellationToken ct = default);

        /// <summary>
        /// Persists the typed config record for <paramref name="nodeId"/>.
        /// </summary>
        Task SaveNodeConfigAsync(string nodeId, NodeConfigRecord config,
            CancellationToken ct = default);

        /// <summary>
        /// Removes the config for <paramref name="nodeId"/>.
        /// When <paramref name="archive"/> is <see langword="true"/> and the backing store
        /// is file-based, the config file is renamed to <c>.json.bak</c> instead of deleted.
        /// Returns <see langword="true"/> if a config was found and removed or archived.
        /// </summary>
        Task<bool> RemoveNodeConfigAsync(string nodeId, bool archive = false,
            CancellationToken ct = default);

        /// <summary>
        /// Returns the physical filesystem path to the config file for this node, or
        /// <see langword="null"/> when the backing store is not file-based.
        /// Used only for display and diagnostics.
        /// </summary>
        string? GetNodeConfigPath(string nodeId);
    }
}