using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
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
        /// Optional cluster identifier for the cluster this node is intended to join.
        /// Persisted as <c>cluster.id</c> in the generated config file.
        /// </summary>
        public string? ClusterId { get; set; }

        /// <summary>
        /// Role of this node: <c>ControllerBroker</c>, <c>Broker</c>, or <c>Observer</c>.
        /// Defaults to <c>Broker</c>.
        /// </summary>
        public string Role { get; set; } = NodeRole.Broker.ToString();

        /// <summary>
        /// Typed view of <see cref="Role"/> for new code paths.
        /// The string property remains for backward-compatible admin and JSON callers.
        /// </summary>
        public NodeRole RoleKind
        {
            get => NodeRoleText.ParseOrDefault(Role, NodeRole.Broker);
            set => Role = value.ToString();
        }

        /// <summary>
        /// Base URL for the node's admin HTTP server, e.g. <c>http://localhost:9091</c>.
        /// Used to probe liveness and register in the <see cref="INodeRegistry"/>.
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
}
