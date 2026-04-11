using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Persistence contract for operator-facing node projection records.
    /// This store owns the durable async view of registered remote nodes.
    /// </summary>
    public interface INodeProjectionStore
    {
        /// <summary>Returns all registered nodes.</summary>
        Task<IReadOnlyList<RemoteNodeInfo>> GetAllNodesAsync(CancellationToken ct = default);

        /// <summary>Returns a single node or <see langword="null"/> if not found.</summary>
        Task<RemoteNodeInfo?> GetNodeAsync(string nodeId, CancellationToken ct = default);

        /// <summary>
        /// Insert or replace a node projection record.
        /// If a node with the same <see cref="RemoteNodeInfo.NodeId"/> already exists it is
        /// overwritten in full.
        /// </summary>
        Task UpsertNodeAsync(RemoteNodeInfo node, CancellationToken ct = default);

        /// <summary>
        /// Removes the node projection record.
        /// Returns <see langword="true"/> if a record was found and removed.
        /// </summary>
        Task<bool> RemoveNodeAsync(string nodeId, CancellationToken ct = default);

        /// <summary>
        /// Patches only the ephemeral runtime fields of an existing node record.
        /// Used by background health-check loops when projection status persistence is needed.
        /// </summary>
        Task UpdateNodeStatusAsync(string nodeId, string status, int topicCount,
            TimeSpan uptime, CancellationToken ct = default);

        /// <returns><see langword="true"/> if a projection record exists for the node.</returns>
        Task<bool> NodeExistsAsync(string nodeId, CancellationToken ct = default);
    }
}