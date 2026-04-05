using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ══════════════════════════════════════════════════════════════════════════
    // Request / result types for INodeAdminManager
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Describes a streaming node that the admin wants to register or update.
    /// Used as the input type for <see cref="INodeAdminManager"/> operations.
    /// </summary>
    public sealed class NodeSpec
    {
        /// <summary>
        /// Stable identifier, e.g. <c>node-leader</c>, <c>node-follower-1</c>.
        /// Required for all operations.
        /// </summary>
        public string NodeId { get; set; } = string.Empty;

        /// <summary>
        /// Role of this node: <c>ControllerBroker</c>, <c>Broker</c>, or <c>Observer</c>.
        /// Defaults to <c>Broker</c>.
        /// </summary>
        public string Role { get; set; } = "Broker";

        /// <summary>
        /// Base URL for the node's admin HTTP server, e.g. <c>http://localhost:9091</c>.
        /// Used to probe liveness and register in the <see cref="INodeRegistry"/>.
        /// </summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>
        /// HTTP port the node binds to for its health/admin endpoint.
        /// Written to the <c>metricsPort</c> field in the generated config file.
        /// </summary>
        public int Port { get; set; }

        /// <summary>Human-readable label shown in node listings.</summary>
        public string? Label { get; set; }

        /// <summary>
        /// URL of the leader node this node should follow.
        /// Leave null when this node IS the leader.
        /// </summary>
        public string? LeaderUrl { get; set; }

        /// <summary>
        /// Storage backend for this node: <c>memory</c>, <c>file</c>, <c>sqlite</c>,
        /// <c>litedb</c>, <c>postgres</c>, <c>sqlserver</c>, <c>redis</c>.
        /// Defaults to <c>memory</c>.
        /// </summary>
        public string StorageProvider { get; set; } = "memory";

        /// <summary>
        /// Provider-specific settings, written under the <c>storage.{provider}.*</c> section
        /// of the generated config file.
        /// <para>
        /// Common keys (keyed by provider):
        /// <list type="bullet">
        ///   <item><c>file</c> → <c>dataDir</c></item>
        ///   <item><c>sqlite</c> → <c>connectionString</c></item>
        ///   <item><c>litedb</c> → <c>connectionString</c></item>
        ///   <item><c>postgres</c> → <c>connectionString</c></item>
        ///   <item><c>sqlserver</c> → <c>connectionString</c></item>
        ///   <item><c>redis</c> → <c>connectionString</c></item>
        /// </list>
        /// </para>
        /// </summary>
        public Dictionary<string, string> StorageConfig { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Known cluster seed URLs, e.g. <c>["http://localhost:9091","http://localhost:9092"]</c>.
        /// When set, written to the <c>cluster.seeds</c> field as a comma-separated string.
        /// </summary>
        public string[]? ClusterSeeds { get; set; }

        /// <summary>
        /// Replication factor written to <c>cluster.replicationFactor</c>.
        /// Only relevant when <see cref="ClusterSeeds"/> is set.
        /// </summary>
        public int ReplicationFactor { get; set; } = 1;
    }

    // ── Cluster spec ──────────────────────────────────────────────────────────

    /// <summary>
    /// Describes a new cluster to create via <see cref="INodeAdminManager.CreateClusterAsync"/>.
    /// All listed nodes will have their config files written/updated with the
    /// cluster seed list so they can find each other on startup.
    /// </summary>
    public sealed class ClusterSpec
    {
        /// <summary>
        /// Stable identifier for this cluster, e.g. <c>prod-cluster-01</c>.
        /// Written to each node's config as <c>cluster.id</c>.
        /// </summary>
        public string ClusterId { get; set; } = $"cluster-{Guid.NewGuid().ToString("N")[..8]}";

        /// <summary>Minimum number of in-sync replicas required for writes to succeed.</summary>
        public int ReplicationFactor { get; set; } = 1;

        /// <summary>
        /// All nodes that should form this cluster.
        /// The admin manager will write a config file for each and link them via
        /// cluster seeds (<see cref="NodeSpec.ClusterSeeds"/>).
        /// </summary>
        public List<NodeSpec> Nodes { get; set; } = new();
    }

    // ── Result ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Outcome of an <see cref="INodeAdminManager"/> operation.
    /// Never throws — errors are captured in <see cref="Error"/>.
    /// </summary>
    public sealed class NodeAdminResult
    {
        /// <summary><see langword="true"/> when the operation completed without error.</summary>
        public bool Success { get; init; }

        /// <summary>Human-readable error message when <see cref="Success"/> is false.</summary>
        public string? Error { get; init; }

        /// <summary>Node identifier affected by the operation.</summary>
        public string? NodeId { get; init; }

        /// <summary>
        /// Absolute path to the config file written or updated by the operation.
        /// Null when no file was produced (e.g. query operations or remove without file-delete).
        /// </summary>
        public string? ConfigFilePath { get; init; }

        // ── Factories ─────────────────────────────────────────────────────────

        public static NodeAdminResult Ok(string? nodeId = null, string? configFilePath = null)
            => new() { Success = true, NodeId = nodeId, ConfigFilePath = configFilePath };

        public static NodeAdminResult Fail(string error, string? nodeId = null)
            => new() { Success = false, Error = error, NodeId = nodeId };
    }
}
