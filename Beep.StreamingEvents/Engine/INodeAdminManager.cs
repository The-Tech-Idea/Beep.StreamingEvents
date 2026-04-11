using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Admin plane for a Beep streaming cluster.
    /// Implementations register and remove nodes, rewrite per-node JSON config files,
    /// and wire up cluster topology (seed lists, replication factor, storage providers).
    ///
    /// Obtain an instance via <see cref="BeepStreaming.CreateAdminManager"/>.
    /// </summary>
    public interface INodeAdminManager
    {
        // ── Node lifecycle ────────────────────────────────────────────────────

        /// <summary>
        /// Registers a brand-new node.
        /// Creates <c>beep-node-{nodeId}.json</c> in the configured directory and adds
        /// an entry to the <see cref="INodeRegistry"/>.
        /// </summary>
        Task<NodeAdminResult> RegisterNodeAsync(NodeSpec spec, CancellationToken ct = default);

        /// <summary>
        /// Removes a node from the registry and archives its config file
        /// (<c>.bak</c> suffix), or deletes it if <paramref name="deleteConfigFile"/> is true.
        /// </summary>
        Task<NodeAdminResult> RemoveNodeAsync(string nodeId, bool deleteConfigFile = false,
            CancellationToken ct = default);

        /// <summary>
        /// Overwrites the config file for an existing node with the values in <paramref name="spec"/>
        /// and refreshes the registry entry.
        /// </summary>
        Task<NodeAdminResult> UpdateNodeAsync(string nodeId, NodeSpec spec,
            CancellationToken ct = default);

        /// <summary>
        /// Changes only the <c>role</c> field in a node's config file and registry entry.
        /// Valid values: <c>ControllerBroker</c>, <c>Broker</c>, <c>Observer</c>.
        /// </summary>
        Task<NodeAdminResult> SetNodeRoleAsync(string nodeId, string role,
            CancellationToken ct = default);

        /// <summary>
        /// Changes the storage provider and associated config in a node's config file.
        /// The storage config dictionary should contain provider-specific keys
        /// (e.g. <c>dataDir</c> for the <c>file</c> provider).
        /// </summary>
        Task<NodeAdminResult> SetNodeStorageAsync(string nodeId, string provider,
            System.Collections.Generic.Dictionary<string, string> storageConfig,
            CancellationToken ct = default);

        // ── Cluster management ────────────────────────────────────────────────

        /// <summary>
        /// Creates a complete cluster: writes config files for every node in
        /// <paramref name="spec"/>, linking each with the full seed list, and
        /// registers all nodes in the <see cref="INodeRegistry"/>.
        /// </summary>
        Task<IReadOnlyList<NodeAdminResult>> CreateClusterAsync(ClusterSpec spec,
            CancellationToken ct = default);

        /// <summary>
        /// Updates a single existing node's config so it joins the cluster described
        /// by <paramref name="seeds"/>. Rewrites the config file and refreshes the registry.
        /// </summary>
        Task<NodeAdminResult> AssignNodeToClusterAsync(string nodeId, string[] seeds,
            int replicationFactor = 1, CancellationToken ct = default);

        /// <summary>
        /// Removes a node's cluster binding: clears <c>cluster.seeds</c> and
        /// <c>cluster.replicationFactor</c> from its config file.
        /// Does NOT remove the node from the <see cref="INodeRegistry"/>.
        /// </summary>
        Task<NodeAdminResult> RemoveNodeFromClusterAsync(string nodeId,
            CancellationToken ct = default);

        // ── Query ─────────────────────────────────────────────────────────────

        /// <summary>Returns all nodes currently registered in the <see cref="INodeRegistry"/>.</summary>
        IReadOnlyList<RemoteNodeInfo> GetAllNodes();

        /// <summary>Returns a single registered node, or null if not found.</summary>
        RemoteNodeInfo? GetNode(string nodeId);

        /// <summary>
        /// Returns registered nodes projected into the admin UI summary shape.
        /// Persistence-backed config is loaded when available and treated as optional enrichment.
        /// </summary>
        Task<IReadOnlyList<NodeSummaryDto>> GetNodeSummariesAsync(CancellationToken ct = default);

        /// <summary>
        /// Probes local, explicit, and subnet-derived addresses for running nodes.
        /// When <see cref="NodeDiscoveryRequest.RegisterDiscovered"/> is true, discovered nodes
        /// are upserted into the shared <see cref="INodeRegistry"/>.
        /// </summary>
        Task<NodeDiscoveryResult> DiscoverNodesAsync(NodeDiscoveryRequest request,
            CancellationToken ct = default);

        /// <summary>
        /// Returns the absolute path to the config file for <paramref name="nodeId"/>,
        /// regardless of whether the file currently exists on disk.
        /// </summary>
        string GetConfigFilePath(string nodeId);

        // ── Config file I/O ───────────────────────────────────────────────────

        /// <summary>
        /// Reads the raw JSON config file for <paramref name="nodeId"/> and wraps it
        /// in a <see cref="BeepStreamConfigFile"/>.
        /// Returns null if the file does not exist.
        /// </summary>
        Task<NodeAdminResult> SaveNodeConfigAsync(string nodeId,
            BeepStreamConfigFile config,
            CancellationToken ct = default);

        /// <summary>
        /// Reads the raw JSON config file for <paramref name="nodeId"/> and wraps it
        /// in a <see cref="BeepStreamConfigFile"/>.
        /// Returns null if the file does not exist.
        /// </summary>
        Task<BeepStreamConfigFile?> LoadNodeConfigAsync(string nodeId,
            CancellationToken ct = default);
    }
}
