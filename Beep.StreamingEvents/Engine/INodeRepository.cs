using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Persistence abstraction for node registrations and per-node configuration data.
    /// <para>
    /// All write operations are idempotent (upsert semantics).
    /// Implementations must support two modes:
    /// <list type="bullet">
    ///   <item><description>JSON files — one <c>beep-nodes.json</c> for the registry, one
    ///   <c>beep-node-{id}.json</c> per node for config.</description></item>
    ///   <item><description>SQLite — two tables (<c>nodes</c> and <c>node_configs</c>) in the
    ///   shared admin database.</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// Implementations also implement <see cref="INodeRegistry"/> so that a single DI
    /// registration can serve both the sync runtime-status interface and this async
    /// persistence interface.
    /// </para>
    /// </summary>
    public interface INodeRepository : INodeRegistry
    {
        // ── Lifecycle ─────────────────────────────────────────────────────────

        /// <summary>
        /// Ensures backing storage is ready (tables created, files/dirs exist).
        /// Safe to call multiple times; no-op after first call.
        /// </summary>
        Task EnsureInitializedAsync(CancellationToken ct = default);

        // ── Node registration CRUD ────────────────────────────────────────────

        /// <summary>Returns all registered nodes.</summary>
        Task<IReadOnlyList<RemoteNodeInfo>> GetAllNodesAsync(CancellationToken ct = default);

        /// <summary>Returns a single node or <see langword="null"/> if not found.</summary>
        Task<RemoteNodeInfo?> GetNodeAsync(string nodeId, CancellationToken ct = default);

        /// <summary>
        /// Insert or replace a node registration record.
        /// If a node with the same <see cref="RemoteNodeInfo.NodeId"/> already exists it is
        /// overwritten in full.
        /// </summary>
        Task UpsertNodeAsync(RemoteNodeInfo node, CancellationToken ct = default);

        /// <summary>
        /// Removes the node registration record.
        /// Returns <see langword="true"/> if a record was found and removed.
        /// </summary>
        Task<bool> RemoveNodeAsync(string nodeId, CancellationToken ct = default);

        /// <summary>
        /// Patches only the ephemeral runtime fields of an existing node record.
        /// Used by background health-check loops; NOT persisted to disk/DB for
        /// JSON-file backends (ephemeral state is kept in-memory only).
        /// </summary>
        Task UpdateNodeStatusAsync(string nodeId, string status, int topicCount,
            TimeSpan uptime, CancellationToken ct = default);

        /// <returns><see langword="true"/> if a registration record exists for the node.</returns>
        Task<bool> NodeExistsAsync(string nodeId, CancellationToken ct = default);

        // ── Probe settings (used by NodeRegistrySyncService) ──────────────────

        /// <summary>Seconds between probes. Implementations may expose this from a config file.<br/>
        /// Return 30 when the backend has no configured value.</summary>
        int ProbeIntervalSeconds { get; }

        /// <summary>Per-probe HTTP timeout in seconds.<br/>
        /// Return 5 when the backend has no configured value.</summary>
        int ProbeTimeoutSeconds { get; }

        // ── Per-node configuration ────────────────────────────────────────────

        /// <summary>
        /// Returns the typed config record for <paramref name="nodeId"/>, or
        /// <see langword="null"/> if no config has been saved for that node.
        /// </summary>
        Task<NodeConfigRecord?> GetNodeConfigAsync(string nodeId, CancellationToken ct = default);

        /// <summary>
        /// Persists the typed config record for <paramref name="nodeId"/>.
        /// Each backend decides how to store the record:
        /// the JSON-file backend serialises it to <c>beep-node-{id}.json</c>;
        /// the SQLite backend stores fields in typed columns.
        /// </summary>
        Task SaveNodeConfigAsync(string nodeId, NodeConfigRecord config,
            CancellationToken ct = default);

        /// <summary>
        /// Removes the config for <paramref name="nodeId"/>.
        /// When <paramref name="archive"/> is <see langword="true"/> and the backing store
        /// is file-based, the config file is renamed to <c>.json.bak</c> instead of deleted.
        /// Returns <see langword="true"/> if a config was found and removed/archived.
        /// </summary>
        Task<bool> RemoveNodeConfigAsync(string nodeId, bool archive = false,
            CancellationToken ct = default);

        // ── Diagnostics ───────────────────────────────────────────────────────

        /// <summary>
        /// Returns the physical filesystem path to the config file for this node, or
        /// <see langword="null"/> when the backing store is not file-based (e.g. SQLite).
        /// Used only for display/diagnostic purposes.
        /// </summary>
        string? GetNodeConfigPath(string nodeId);
    }
}
