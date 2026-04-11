using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe in-memory implementation of <see cref="INodeRegistry"/>.
    /// Backed by a <see cref="ConcurrentDictionary{TKey,TValue}"/>.
    /// </summary>
    public sealed class InMemoryNodeRegistry : INodeRegistry
    {
        private readonly ConcurrentDictionary<string, RemoteNodeInfo> _nodes =
            new(StringComparer.OrdinalIgnoreCase);

        // ── Write ─────────────────────────────────────────────────────────────

        public void Register(RemoteNodeInfo node)
        {
            if (node is null) throw new ArgumentNullException(nameof(node));
            if (string.IsNullOrWhiteSpace(node.NodeId)) throw new ArgumentException("NodeId required.", nameof(node));

            _nodes[node.NodeId] = node;
        }

        public bool Unregister(string nodeId)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return false;
            return _nodes.TryRemove(nodeId, out _);
        }

        public void UpdateStatus(string nodeId, string status, int topicCount, TimeSpan uptime)
        {
            if (!_nodes.TryGetValue(nodeId, out var existing)) return;

            // Replace entry with updated runtime fields
            var updated = new RemoteNodeInfo
            {
                NodeId       = existing.NodeId,
                ClusterId    = existing.ClusterId,
                MembershipState = existing.MembershipState,
                Incarnation  = existing.Incarnation,
                Url          = existing.Url,
                Role         = existing.Role,
                LeaderUrl    = existing.LeaderUrl,
                Label        = existing.Label,
                RegisteredAt = existing.RegisteredAt,
                Version      = existing.Version,
                Status       = status,
                TopicCount   = topicCount,
                Uptime       = uptime,
                LastProbed   = DateTime.UtcNow,
            };

            _nodes[nodeId] = updated;
        }

        // ── Read ──────────────────────────────────────────────────────────────

        public RemoteNodeInfo? Get(string nodeId) =>
            string.IsNullOrWhiteSpace(nodeId)
                ? null
                : _nodes.TryGetValue(nodeId, out var info) ? info : null;

        public IReadOnlyList<RemoteNodeInfo> GetAll() =>
            _nodes.Values.ToList();

        public IReadOnlyList<RemoteNodeInfo> GetLeaders() =>
            _nodes.Values.Where(n => n.IsLeader).ToList();

        public IReadOnlyList<RemoteNodeInfo> GetOrphans() =>
            _nodes.Values
                  .Where(n => !n.IsLeader && string.IsNullOrWhiteSpace(n.LeaderUrl))
                  .ToList();

        public bool Contains(string nodeId) =>
            !string.IsNullOrWhiteSpace(nodeId) && _nodes.ContainsKey(nodeId);

        public int Count => _nodes.Count;
    }
}
