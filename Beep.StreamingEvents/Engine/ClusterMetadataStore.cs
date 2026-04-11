using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace TheTechIdea.Beep.StreamandEvents
{
    // NodeRegistration, ClusterTopicMetadata, MetadataChangedEventArgs → EngineModels.cs

    // ══════════════════════════════════════════════════════════════════════════
    // ClusterMetadataStore
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Thread-safe, versioned, in-memory cluster metadata store.
    /// Single source of truth for node registrations, topics, partition
    /// assignments, and consumer group coordinators.
    /// </summary>
    /// <remarks>
    /// <para><b>Cold-start behaviour:</b> This store is purely in-memory.
    /// On node restart all topology is lost. <c>BeepStreamingCluster.StartAsync</c>
    /// re-creates nodes and topics from <c>BeepStreamClusterConfig</c>,
    /// then all live nodes must re-register via <see cref="RegisterNode"/>.
    /// Consider adding an <c>IClusterMetadataRepository</c> for persistence
    /// (analogous to <c>INodeRegistry / FileBackedNodeRegistry</c>).</para>
    /// </remarks>
    public sealed partial class ClusterMetadataStore
    {
        // ── State ─────────────────────────────────────────────────────────

        private readonly ConcurrentDictionary<string, NodeRegistration> _nodes = new();
        private readonly ConcurrentDictionary<string, ClusterTopicMetadata> _topics = new();
        // key = "topic|partition"
        private readonly ConcurrentDictionary<string, ClusterPartitionAssignment> _assignments = new();
        // groupId → coordinatorNodeId
        private readonly ConcurrentDictionary<string, string> _groupCoordinators = new();

        private int _version;

        /// <summary>Current metadata version (monotonically increasing).</summary>
        public int Version => _version;

        /// <summary>Raised after every mutation.</summary>
        public event EventHandler<MetadataChangedEventArgs> MetadataChanged;

        // ── Node Management ───────────────────────────────────────────────

        public void RegisterNode(NodeRegistration registration)
        {
            if (registration == null) throw new ArgumentNullException(nameof(registration));

            _nodes.TryGetValue(registration.NodeId, out var existing);
            PrepareRegistration(registration, existing);

            _nodes[registration.NodeId] = registration;
            BumpVersion(
                $"Node registered: {registration.NodeId} (membership={registration.MembershipState}, incarnation={registration.Incarnation})");
        }

        public void DeregisterNode(string nodeId)
        {
            _nodes.TryRemove(nodeId, out _);
            BumpVersion($"Node deregistered: {nodeId}");
        }

        public void UpdateNodeHeartbeat(string nodeId, DateTime timestamp)
        {
            if (_nodes.TryGetValue(nodeId, out var reg))
            {
                reg.LastHeartbeat = timestamp;
                if (reg.MembershipState == NodeMembershipState.Joining)
                {
                    reg.MembershipState = NodeMembershipState.Active;
                    BumpVersion($"Node {nodeId} membership -> Active");
                }

                // No version bump for heartbeats — high-frequency, no structural change
            }
        }

        public void UpdateNodeStatus(string nodeId, NodeStatus status)
            => UpdateNodeRuntimeStatus(nodeId, status);

        public NodeRegistration GetNode(string nodeId)
        {
            _nodes.TryGetValue(nodeId, out var reg);
            return reg;
        }

        public IReadOnlyList<NodeRegistration> GetAllNodes()
            => _nodes.Values.ToList();

        /// <summary>Returns only nodes with Broker or ControllerBroker role.</summary>
        public IReadOnlyList<NodeRegistration> GetBrokerNodes()
            => _nodes.Values
                .Where(n => n.Role == NodeRole.Broker || n.Role == NodeRole.ControllerBroker)
                .ToList();

        // ── Topic Management ──────────────────────────────────────────────

        public void RegisterTopic(string topicName, int partitionCount, int replicationFactor)
        {
            _topics[topicName] = new ClusterTopicMetadata
            {
                TopicName = topicName,
                PartitionCount = partitionCount,
                ReplicationFactor = replicationFactor
            };
            BumpVersion($"Topic registered: {topicName} ({partitionCount}p, RF={replicationFactor})");
        }

        public void DeregisterTopic(string topicName)
        {
            _topics.TryRemove(topicName, out _);
            // Also remove assignments for the topic
            var keysToRemove = _assignments.Keys.Where(k => k.StartsWith(topicName + "|")).ToList();
            foreach (var key in keysToRemove)
                _assignments.TryRemove(key, out _);
            BumpVersion($"Topic deregistered: {topicName}");
        }

        public ClusterTopicMetadata GetTopic(string topicName)
        {
            _topics.TryGetValue(topicName, out var meta);
            return meta;
        }

        public IReadOnlyList<ClusterTopicMetadata> GetAllTopics()
            => _topics.Values.ToList();

        // ── Partition Assignment ──────────────────────────────────────────

        public void SetPartitionAssignment(ClusterPartitionAssignment assignment)
        {
            if (assignment == null) throw new ArgumentNullException(nameof(assignment));
            _assignments[AssignmentKey(assignment.Topic, assignment.Partition)] = assignment;
            BumpVersion($"Partition assigned: {assignment.Topic}[{assignment.Partition}] → {assignment.LeaderNodeId}");
        }

        public void SetPartitionAssignments(IReadOnlyList<ClusterPartitionAssignment> assignments)
        {
            if (assignments == null) throw new ArgumentNullException(nameof(assignments));
            foreach (var a in assignments)
                _assignments[AssignmentKey(a.Topic, a.Partition)] = a;
            BumpVersion($"Bulk partition assignment: {assignments.Count} partitions updated");
        }

        public ClusterPartitionAssignment GetPartitionAssignment(string topic, int partition)
        {
            _assignments.TryGetValue(AssignmentKey(topic, partition), out var a);
            return a;
        }

        public IReadOnlyList<ClusterPartitionAssignment> GetTopicAssignments(string topic)
            => _assignments.Values.Where(a => a.Topic == topic).ToList();

        /// <summary>All partition assignments in the cluster.</summary>
        public IReadOnlyList<ClusterPartitionAssignment> GetAllAssignments()
            => _assignments.Values.ToList();

        /// <summary>All partitions assigned to a node (as leader or replica).</summary>
        public IReadOnlyList<ClusterPartitionAssignment> GetNodeAssignments(string nodeId)
            => _assignments.Values
                .Where(a => a.LeaderNodeId == nodeId ||
                            (a.ReplicaNodeIds != null && a.ReplicaNodeIds.Contains(nodeId)))
                .ToList();

        /// <summary>Removes a dead node from all assignments (leader and replica lists).</summary>
        public void RemoveNodeFromAssignments(string nodeId)
        {
            var affected = _assignments.Values
                .Where(a => a.LeaderNodeId == nodeId ||
                            (a.ReplicaNodeIds != null && a.ReplicaNodeIds.Contains(nodeId)))
                .ToList();

            foreach (var old in affected)
            {
                var newReplicas = old.ReplicaNodeIds?.Where(r => r != nodeId).ToList()
                                  ?? new List<string>();
                var newIsr = old.IsrNodeIds?.Where(r => r != nodeId).ToList()
                             ?? new List<string>();
                var newLeader = old.LeaderNodeId == nodeId ? null : old.LeaderNodeId;

                _assignments[AssignmentKey(old.Topic, old.Partition)] = new ClusterPartitionAssignment
                {
                    Topic = old.Topic,
                    Partition = old.Partition,
                    LeaderNodeId = newLeader,
                    ReplicaNodeIds = newReplicas,
                    IsrNodeIds = newIsr
                };
            }

            if (affected.Count > 0)
                BumpVersion($"Node {nodeId} removed from {affected.Count} partition assignments");
        }

        // ── Consumer Group Coordination ──────────────────────────────────

        public void AssignGroupCoordinator(string groupId, string coordinatorNodeId)
        {
            _groupCoordinators[groupId] = coordinatorNodeId;
            BumpVersion($"Group {groupId} → coordinator {coordinatorNodeId}");
        }

        public string GetGroupCoordinator(string groupId)
        {
            _groupCoordinators.TryGetValue(groupId, out var nodeId);
            return nodeId;
        }

        public string GetOrAssignGroupCoordinator(string groupId)
        {
            if (string.IsNullOrWhiteSpace(groupId))
                throw new ArgumentException("Group ID is required.", nameof(groupId));

            if (_groupCoordinators.TryGetValue(groupId, out var existing))
                return existing;

            var brokers = GetAvailableBrokerNodes()
                .OrderBy(n => n.NodeId)
                .ToList();

            if (brokers.Count == 0)
                throw new InvalidOperationException("No broker nodes available");

            var hash = Math.Abs(groupId.GetHashCode(StringComparison.Ordinal));
            var coordinatorNodeId = brokers[hash % brokers.Count].NodeId;

            if (_groupCoordinators.TryAdd(groupId, coordinatorNodeId))
            {
                BumpVersion($"Group {groupId} → coordinator {coordinatorNodeId}");
                return coordinatorNodeId;
            }

            return _groupCoordinators[groupId];
        }

        public IReadOnlyList<string> GetGroupsCoordinatedBy(string nodeId)
            => _groupCoordinators
                .Where(kv => kv.Value == nodeId)
                .Select(kv => kv.Key)
                .ToList();

        /// <summary>Redistributes consumer groups from a dead node to other brokers.</summary>
        public void ReassignGroupsFromNode(string deadNodeId)
        {
            var groups = GetGroupsCoordinatedBy(deadNodeId);
            if (groups.Count == 0) return;

            var brokers = GetAvailableBrokerNodes()
                .Where(n => n.NodeId != deadNodeId)
                .ToList();

            if (brokers.Count == 0) return;

            int idx = 0;
            foreach (var groupId in groups)
            {
                _groupCoordinators[groupId] = brokers[idx % brokers.Count].NodeId;
                idx++;
            }

            BumpVersion($"Reassigned {groups.Count} consumer groups from dead node {deadNodeId}");
        }

        // ── Metadata Snapshot ────────────────────────────────────────────

        /// <summary>Returns a consistent immutable snapshot of all cluster metadata.</summary>
        public ClusterMetadata GetSnapshot()
        {
            var controllerNode = _nodes.Values.FirstOrDefault(
                n => n.Role == NodeRole.Controller || n.Role == NodeRole.ControllerBroker);

            return new ClusterMetadata
            {
                ClusterId = null, // Set by caller (cluster knows its own ID)
                ControllerNodeId = controllerNode?.NodeId,
                Assignments = _assignments.Values.ToList(),
                NodeRoles = _nodes.Values.ToDictionary(n => n.NodeId, n => n.Role),
                MetadataVersion = _version
            };
        }

        // ── Internal ─────────────────────────────────────────────────────

        private static string AssignmentKey(string topic, int partition) => $"{topic}|{partition}";

        private void BumpVersion(string description)
        {
            var v = Interlocked.Increment(ref _version);
            MetadataChanged?.Invoke(this, new MetadataChangedEventArgs
            {
                NewVersion = v,
                ChangeDescription = description
            });
        }
    }
}
