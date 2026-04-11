using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Describes how the admin plane should probe for nodes.
    /// Supports localhost scans, explicit addresses, and a subnet prefix with host range.
    /// </summary>
    public sealed class NodeDiscoveryRequest
    {
        /// <summary>
        /// Explicit hostnames or URLs to probe.
        /// Values can be full URLs (<c>http://node:9091</c>), host:port pairs, or plain hosts.
        /// </summary>
        public List<string> Addresses { get; set; } = new();

        /// <summary>
        /// Ports to combine with localhost, subnet hosts, and plain host entries.
        /// Defaults to the common demo/admin ports.
        /// </summary>
        public List<int> Ports { get; set; } = new() { 9090, 9091, 9092, 9093 };

        /// <summary>
        /// When true, probes <c>localhost</c>, <c>127.0.0.1</c>, and the current machine name.
        /// </summary>
        public bool IncludeLocalMachine { get; set; } = true;

        /// <summary>
        /// Optional IPv4 subnet prefix such as <c>192.168.1</c>.
        /// When set, the host range is expanded using <see cref="StartHost"/> and <see cref="EndHost"/>.
        /// </summary>
        public string? NetworkPrefix { get; set; }

        /// <summary>First host number to probe when <see cref="NetworkPrefix"/> is set.</summary>
        public int StartHost { get; set; } = 1;

        /// <summary>Last host number to probe when <see cref="NetworkPrefix"/> is set.</summary>
        public int EndHost { get; set; } = 32;

        /// <summary>Per-request timeout in milliseconds for each probe.</summary>
        public int TimeoutMs { get; set; } = 1000;

        /// <summary>
        /// When true, discovered nodes are upserted into the shared <see cref="INodeRegistry"/>.
        /// </summary>
        public bool RegisterDiscovered { get; set; }
    }

    /// <summary>Single discovered node result returned to the admin UI.</summary>
    public sealed class DiscoveredNodeInfo
    {
        public string    NodeId            { get; set; } = string.Empty;
        public string?   ClusterId         { get; set; }
        public string    MembershipState   { get; set; } = string.Empty;
        public long      Incarnation       { get; set; }
        public string    Url               { get; set; } = string.Empty;
        public string    Role              { get; set; } = string.Empty;
        public string    Status            { get; set; } = string.Empty;
        public string?   LeaderUrl         { get; set; }
        public string    Label             { get; set; } = string.Empty;
        public int       TopicCount        { get; set; }
        public TimeSpan  Uptime            { get; set; }
        public string    Version           { get; set; } = string.Empty;
        public bool      AlreadyRegistered { get; set; }
        public string    DiscoverySource   { get; set; } = string.Empty;
    }

    /// <summary>Aggregate discovery response containing probed URLs and discovered nodes.</summary>
    public sealed class NodeDiscoveryResult
    {
        public IReadOnlyList<DiscoveredNodeInfo> Nodes      { get; init; } = Array.Empty<DiscoveredNodeInfo>();
        public IReadOnlyList<string>             ProbedUrls { get; init; } = Array.Empty<string>();
        public int                               AddedCount { get; init; }
    }
}