using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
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
}