using System;
using System.Collections.Generic;
using System.IO;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ══════════════════════════════════════════════════════════════════════════
    // JSON model — persisted in beep-nodes.json
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Root object of <c>beep-nodes.json</c>.
    /// Only the stable, operator-supplied fields are persisted.
    /// Runtime state (status, topicCount, uptime, lastProbed) lives only in memory
    /// and is refreshed by <see cref="NodeRegistrySyncService"/> on each probe cycle.
    /// </summary>
    public sealed class NodeRegistryFile
    {
        /// <summary>Comment / description shown at the top of the file.</summary>
        public string? Description { get; set; }

        /// <summary>How often (seconds) the sync service probes each registered node.</summary>
        public int ProbeIntervalSeconds { get; set; } = 30;

        /// <summary>Per-probe HTTP timeout in seconds.</summary>
        public int ProbeTimeoutSeconds { get; set; } = 5;

        /// <summary>The list of known remote nodes.</summary>
        public List<NodeRegistryEntry> Nodes { get; set; } = new();
    }

    /// <summary>
    /// Persistent record for a single remote node.
    /// Maps 1-to-1 with <see cref="RemoteNodeInfo"/> but contains only the
    /// fields that the operator supplies — not ephemeral runtime metrics.
    /// </summary>
    public sealed class NodeRegistryEntry
    {
        /// <summary>Stable node identifier, e.g. <c>node-leader-01</c>.</summary>
        public string NodeId { get; set; } = string.Empty;

        /// <summary>
        /// Optional cluster identifier associated with this projected node entry.
        /// </summary>
        public string? ClusterId { get; set; }

        /// <summary>
        /// Base URL of the node's admin HTTP server, e.g. <c>http://node-leader:9091</c>.
        /// </summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>
        /// Role hint: <c>ControllerBroker</c>, <c>Broker</c>, or <c>Observer</c>.
        /// Overridden by whatever the node reports at probe time.
        /// </summary>
        public string Role { get; set; } = "Broker";

        /// <summary>Optional human-readable label shown in <c>node remote-list</c>.</summary>
        public string? Label { get; set; }

        /// <summary>
        /// URL of the leader this node follows.
        /// Empty / null when the node is itself a leader or a standalone orphan.
        /// </summary>
        public string? LeaderUrl { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Path resolution helpers (mirrors the cascade used for beep-node.json)
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Resolves the list of candidate paths for <c>beep-nodes.json</c>, in priority order:
    /// <list type="number">
    ///   <item><description>Current working directory</description></item>
    ///   <item><description><c>~/.beep/beep-nodes.json</c> (user home dir)</description></item>
    ///   <item><description><c>/etc/beep/beep-nodes.json</c> (system-wide, Linux/macOS)</description></item>
    /// </list>
    /// The <em>write target</em> (<see cref="DefaultWritePath"/>) is always the user-home
    /// path so that CLI commands never require root access.
    /// </summary>
    public static class NodeRegistryPaths
    {
        private const string FileName = "beep-nodes.json";

        /// <summary>All candidate read locations, highest priority first.</summary>
        public static IReadOnlyList<string> CandidatePaths { get; } = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), FileName),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".beep", FileName),
            Path.Combine("/etc", "beep", FileName),
        };

        /// <summary>
        /// The path that <see cref="FileBackedNodeRegistry"/> writes to.
        /// Defaults to <c>~/.beep/beep-nodes.json</c> (created if absent).
        /// </summary>
        public static string DefaultWritePath { get; } =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".beep", FileName);

        /// <summary>
        /// Returns the first candidate path that exists on disk,
        /// or <see cref="DefaultWritePath"/> if none exist.
        /// </summary>
        public static string Resolve()
        {
            foreach (var path in CandidatePaths)
                if (File.Exists(path)) return path;
            return DefaultWritePath;
        }
    }
}
