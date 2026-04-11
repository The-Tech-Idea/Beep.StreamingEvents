using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Typed record that captures all configuration fields for a single streaming node.
    /// This is the domain model exchanged between <see cref="INodeAdminManager"/> and
    /// <see cref="INodeRepository"/>; each repository backend decides how to persist it.
    /// <list type="bullet">
    ///   <item><description>JSON-file backend — serialises to/from <c>beep-node-{id}.json</c>
    ///   in the legacy format.</description></item>
    ///   <item><description>SQLite backend — maps to individual typed columns in
    ///   <c>node_configs</c>.</description></item>
    /// </list>
    /// </summary>
    public sealed class NodeConfigRecord
    {
        // ── Identity ──────────────────────────────────────────────────────────

        /// <summary>Stable node identifier persisted in bootstrap configuration.</summary>
        public string? NodeId { get; set; }

        /// <summary>
        /// Optional cluster identifier persisted with the node bootstrap configuration.
        /// Stored as <c>cluster.id</c> in JSON-backed config files.
        /// </summary>
        public string? ClusterId { get; set; }

        /// <summary>
        /// Backward-compatible string representation of the node role in persisted config.
        /// New code should prefer <see cref="RoleKind"/>.
        /// </summary>
        public string? Role   { get; set; }

        /// <summary>
        /// Typed view of <see cref="Role"/> when the stored value matches a known
        /// <see cref="NodeRole"/> member; otherwise <see langword="null"/>.
        /// </summary>
        public NodeRole? RoleKind
        {
            get => NodeRoleText.TryParse(Role, out var role) ? role : null;
            set => Role = value?.ToString();
        }

        /// <summary>
        /// Optional advertised endpoint for the node's admin HTTP surface.
        /// Stored as <c>node.endpoint</c> when present.
        /// </summary>
        public string? AdvertisedEndpoint { get; set; }

        // ── HTTP / metrics ────────────────────────────────────────────────────

        /// <summary>HTTP admin-endpoint port. 0 means "not configured".</summary>
        public int Port { get; set; }

        // ── Storage ───────────────────────────────────────────────────────────

        /// <summary>Storage backend name: memory, file, sqlite, litedb, postgres, sqlserver, redis.</summary>
        public string? StorageProvider { get; set; }

        /// <summary>Only used when <see cref="StorageProvider"/> is <c>file</c>.</summary>
        public string? StorageDataDir { get; set; }

        /// <summary>Connection string for SQL/store-based providers (sqlite, litedb, postgres, sqlserver, redis).</summary>
        public string? StorageConnectionString { get; set; }

        // ── Cluster ───────────────────────────────────────────────────────────

        /// <summary>Comma-separated list of seed node URLs.</summary>
        public string? ClusterSeeds { get; set; }

        public int ReplicationFactor { get; set; } = 1;

        // ── Extra ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Any provider-specific key-value pairs that do not fit the structured fields above.
        /// Persisted as a JSON object in a single <c>extra_json</c> column in SQLite,
        /// or written inline into the JSON file.
        /// </summary>
        public Dictionary<string, string>? Extra { get; set; }
    }
}
