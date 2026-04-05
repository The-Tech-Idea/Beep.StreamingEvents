using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Registry of remote streaming nodes discovered or manually connected by the operator.
    /// This is an in-process index — it does NOT persist across restarts unless a concrete
    /// implementation adds persistence on top.
    /// </summary>
    public interface INodeRegistry
    {
        // ── Write ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Add or replace a remote node entry.
        /// If a node with the same <see cref="RemoteNodeInfo.NodeId"/> already exists, the
        /// existing entry is replaced in full.
        /// </summary>
        void Register(RemoteNodeInfo node);

        /// <summary>Remove the entry with the given <paramref name="nodeId"/>.</summary>
        /// <returns><see langword="true"/> if an entry was found and removed.</returns>
        bool Unregister(string nodeId);

        /// <summary>
        /// Patch the runtime fields of an existing registry entry without replacing it entirely.
        /// Used by background health-check loops.
        /// </summary>
        void UpdateStatus(string nodeId, string status, int topicCount, System.TimeSpan uptime);

        // ── Read ──────────────────────────────────────────────────────────────

        /// <returns>The registered entry or <see langword="null"/> if not found.</returns>
        RemoteNodeInfo? Get(string nodeId);

        /// <returns>Snapshot of all registered nodes (safe to iterate; no lock held).</returns>
        IReadOnlyList<RemoteNodeInfo> GetAll();

        /// <returns>All nodes whose role is <c>ControllerBroker</c>.</returns>
        IReadOnlyList<RemoteNodeInfo> GetLeaders();

        /// <summary>
        /// Returns nodes that are not following any leader, i.e.
        /// <see cref="RemoteNodeInfo.LeaderUrl"/> is null or empty AND the node is not itself
        /// a leader.  These are candidates to be adopted by a leader via
        /// <see cref="RemoteNodeClient.RequestAddOrphanAsync"/>.
        /// </summary>
        IReadOnlyList<RemoteNodeInfo> GetOrphans();

        /// <returns><see langword="true"/> if the registry contains the <paramref name="nodeId"/>.</returns>
        bool Contains(string nodeId);

        /// <summary>Total number of entries currently in the registry.</summary>
        int Count { get; }
    }
}
