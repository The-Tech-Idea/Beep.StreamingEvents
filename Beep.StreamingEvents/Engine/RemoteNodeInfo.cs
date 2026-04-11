using System;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Snapshot of a remote streaming node as known to the local <see cref="INodeRegistry"/>.
    /// Populated by probing the node's <c>/info</c> HTTP endpoint via <see cref="RemoteNodeClient"/>.
    /// </summary>
    public sealed class RemoteNodeInfo
    {
        // ── Identity ──────────────────────────────────────────────────────────

        /// <summary>Stable node identifier (matches <c>node.id</c> in the remote config).</summary>
        public string NodeId { get; set; } = string.Empty;

        /// <summary>
        /// Optional cluster identifier associated with this node projection.
        /// This is projection metadata and not an authoritative membership record.
        /// </summary>
        public string? ClusterId { get; set; }

        /// <summary>
        /// Base URL of the node's admin HTTP server, e.g. <c>http://node-leader:9091</c>.
        /// Used by <see cref="RemoteNodeClient"/> for all subsequent calls.
        /// This remains as the backward-compatible alias for <see cref="AdvertisedEndpoint"/>.
        /// </summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>
        /// Preferred name for the node's advertised admin endpoint.
        /// This aliases <see cref="Url"/> for backward compatibility.
        /// </summary>
        public string AdvertisedEndpoint
        {
            get => Url;
            set => Url = value;
        }

        // ── Role &amp; topology ─────────────────────────────────────────────────

        /// <summary>
        /// Role this node reports: <c>ControllerBroker</c>, <c>Broker</c>, or <c>Observer</c>.
        /// </summary>
        public string Role { get; set; } = string.Empty;

        /// <summary>
        /// Typed view of <see cref="Role"/> when the reported value matches a known
        /// <see cref="NodeRole"/> member; otherwise <see langword="null"/>.
        /// </summary>
        public NodeRole? RoleKind
        {
            get => NodeRoleText.TryParse(Role, out var role) ? role : null;
            set => Role = value?.ToString() ?? string.Empty;
        }

        /// <summary>
        /// <see langword="true"/> when the node's role is <c>ControllerBroker</c> (leader).
        /// A leader node accepts POST /admin/nodes to register new orphan nodes.
        /// </summary>
        public bool IsLeader => RoleKind is NodeRole.ControllerBroker or NodeRole.Controller;

        /// <summary>
        /// URL of the leader this node follows.  Empty / null when this node IS the leader
        /// or when the node is a standalone orphan that has not yet joined a cluster.
        /// </summary>
        public string? LeaderUrl { get; set; }

        // ── Runtime state ─────────────────────────────────────────────────────

        /// <summary>Last reported node status: <c>Running</c>, <c>Stopped</c>, <c>Degraded</c>, etc.</summary>
        public string Status { get; set; } = "Unknown";

        /// <summary>
        /// Projected cluster membership state for this node.
        /// This is an operator-visible projection, not the authoritative controller record.
        /// </summary>
        public string MembershipState { get; set; } = string.Empty;

        /// <summary>
        /// Typed view of <see cref="MembershipState"/> when it matches a known
        /// <see cref="NodeMembershipState"/> value.
        /// </summary>
        public NodeMembershipState? MembershipStateKind
        {
            get => Enum.TryParse<NodeMembershipState>(MembershipState, ignoreCase: true, out var state)
                ? state
                : null;
            set => MembershipState = value?.ToString() ?? string.Empty;
        }

        /// <summary>
        /// Monotonic incarnation token assigned by the controller-owned membership plane.
        /// </summary>
        public long Incarnation { get; set; }

        /// <summary>Number of topics the node currently knows about.</summary>
        public int TopicCount { get; set; }

        /// <summary>Node uptime at the moment of last probe.</summary>
        public TimeSpan Uptime { get; set; }

        /// <summary>Version string reported by the remote node.</summary>
        public string Version { get; set; } = string.Empty;

        // ── Registry metadata ─────────────────────────────────────────────────

        /// <summary>UTC timestamp of the last successful probe against <see cref="Url"/>.</summary>
        public DateTime LastProbed { get; set; } = DateTime.MinValue;

        /// <summary>
        /// UTC timestamp when this entry was first registered in the local registry.
        /// </summary>
        public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Optional human-readable label set by the operator when connecting.
        /// If not provided, defaults to <see cref="NodeId"/>.
        /// </summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>Convenience check: node is known and currently running.</summary>
        public bool IsOnline => string.Equals(Status, "Running", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(Status, "Healthy", StringComparison.OrdinalIgnoreCase);
    }
}
