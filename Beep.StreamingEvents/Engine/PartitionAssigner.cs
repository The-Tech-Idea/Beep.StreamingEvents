using System;
using System.Collections.Generic;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Stateless partition assignment engine.
    /// Takes current state, returns new <see cref="ClusterPartitionAssignment"/> lists.
    /// Supports RoundRobin, Range, and Sticky strategies.
    /// </summary>
    public sealed class PartitionAssigner
    {
        /// <summary>
        /// Compute full partition assignments for all topics across available broker nodes.
        /// Used on initial startup and full rebalance.
        /// </summary>
        public IReadOnlyList<ClusterPartitionAssignment> AssignAll(
            IReadOnlyList<ClusterTopicMetadata> topics,
            IReadOnlyList<NodeRegistration> brokerNodes,
            ReplicationConfig replication,
            AssignmentStrategy strategy = AssignmentStrategy.RoundRobin)
        {
            if (topics == null || topics.Count == 0) return Array.Empty<ClusterPartitionAssignment>();
            if (brokerNodes == null || brokerNodes.Count == 0) return Array.Empty<ClusterPartitionAssignment>();

            return strategy switch
            {
                AssignmentStrategy.Range => AssignRange(topics, brokerNodes, replication),
                AssignmentStrategy.RoundRobin => AssignRoundRobin(topics, brokerNodes, replication),
                AssignmentStrategy.Sticky or AssignmentStrategy.CooperativeSticky =>
                    AssignRoundRobin(topics, brokerNodes, replication), // Sticky degrades to RR for full assign
                _ => AssignRoundRobin(topics, brokerNodes, replication)
            };
        }

        /// <summary>
        /// Compute minimal-movement reassignment when a new node joins.
        /// Steals some partitions from overloaded nodes to the new node.
        /// </summary>
        public IReadOnlyList<ClusterPartitionAssignment> ReassignOnNodeJoin(
            IReadOnlyList<ClusterPartitionAssignment> currentAssignments,
            NodeRegistration newNode,
            IReadOnlyList<NodeRegistration> allBrokerNodes,
            ReplicationConfig replication)
        {
            if (currentAssignments == null || currentAssignments.Count == 0)
                return Array.Empty<ClusterPartitionAssignment>();
            if (allBrokerNodes == null || allBrokerNodes.Count == 0)
                return currentAssignments;

            var nodeIds = allBrokerNodes.Select(n => n.NodeId).ToList();
            int nodeCount = nodeIds.Count;
            int totalPartitions = currentAssignments.Count;
            int idealPerNode = totalPartitions / nodeCount;
            int remainder = totalPartitions % nodeCount;

            // Count current leaders per node
            var leaderCounts = new Dictionary<string, int>();
            foreach (var nid in nodeIds) leaderCounts[nid] = 0;
            foreach (var a in currentAssignments)
            {
                if (a.LeaderNodeId != null && leaderCounts.ContainsKey(a.LeaderNodeId))
                    leaderCounts[a.LeaderNodeId]++;
            }

            // New node starts at 0
            if (!leaderCounts.ContainsKey(newNode.NodeId))
                leaderCounts[newNode.NodeId] = 0;

            // Move partitions from overloaded nodes to the new node
            int rf = Math.Min(replication.ReplicationFactor, nodeCount);
            var result = new List<ClusterPartitionAssignment>(currentAssignments.Count);

            foreach (var a in currentAssignments)
            {
                string currentLeader = a.LeaderNodeId;
                int maxForLeader = idealPerNode + (leaderCounts.Keys.ToList().IndexOf(currentLeader) < remainder ? 1 : 0);

                if (currentLeader != null &&
                    leaderCounts.TryGetValue(currentLeader, out var cnt) &&
                    cnt > maxForLeader &&
                    leaderCounts[newNode.NodeId] < idealPerNode)
                {
                    // Move this partition's leadership to new node
                    leaderCounts[currentLeader]--;
                    leaderCounts[newNode.NodeId]++;

                    var replicas = BuildReplicaList(newNode.NodeId, nodeIds, rf);
                    result.Add(new ClusterPartitionAssignment
                    {
                        Topic = a.Topic,
                        Partition = a.Partition,
                        LeaderNodeId = newNode.NodeId,
                        ReplicaNodeIds = replicas,
                        IsrNodeIds = replicas
                    });
                }
                else
                {
                    // Keep current assignment, but ensure new node appears in replicas if needed
                    var replicas = BuildReplicaList(a.LeaderNodeId, nodeIds, rf);
                    result.Add(new ClusterPartitionAssignment
                    {
                        Topic = a.Topic,
                        Partition = a.Partition,
                        LeaderNodeId = a.LeaderNodeId,
                        ReplicaNodeIds = replicas,
                        IsrNodeIds = replicas
                    });
                }
            }

            return result;
        }

        /// <summary>
        /// Compute reassignment when a node fails/leaves.
        /// Promotes ISR followers to leaders. Assigns new replicas to maintain RF.
        /// </summary>
        public IReadOnlyList<ClusterPartitionAssignment> ReassignOnNodeFailure(
            IReadOnlyList<ClusterPartitionAssignment> currentAssignments,
            string deadNodeId,
            IReadOnlyList<NodeRegistration> remainingBrokerNodes,
            ReplicationConfig replication)
        {
            if (currentAssignments == null || currentAssignments.Count == 0)
                return Array.Empty<ClusterPartitionAssignment>();

            var nodeIds = remainingBrokerNodes?.Select(n => n.NodeId).ToList()
                          ?? new List<string>();
            int rf = Math.Min(replication.ReplicationFactor, Math.Max(nodeIds.Count, 1));

            var result = new List<ClusterPartitionAssignment>(currentAssignments.Count);

            foreach (var a in currentAssignments)
            {
                string leader = a.LeaderNodeId;
                var isrWithout = (a.IsrNodeIds ?? Array.Empty<string>())
                    .Where(id => id != deadNodeId).ToList();
                var replicasWithout = (a.ReplicaNodeIds ?? Array.Empty<string>())
                    .Where(id => id != deadNodeId).ToList();

                if (leader == deadNodeId)
                {
                    // Promote first ISR follower; fall back to any replica
                    leader = isrWithout.FirstOrDefault()
                             ?? replicasWithout.FirstOrDefault();
                }

                if (leader == null && nodeIds.Count > 0)
                {
                    // No ISR/replica left — assign to the least-loaded node
                    leader = nodeIds[result.Count % nodeIds.Count];
                }

                var newReplicas = BuildReplicaList(leader, nodeIds, rf);

                result.Add(new ClusterPartitionAssignment
                {
                    Topic = a.Topic,
                    Partition = a.Partition,
                    LeaderNodeId = leader,
                    ReplicaNodeIds = newReplicas,
                    IsrNodeIds = newReplicas // After failover, ISR = all replicas (they'll catch up)
                });
            }

            return result;
        }

        // ══════════════════════════════════════════════════════════════════
        // Strategy implementations
        // ══════════════════════════════════════════════════════════════════

        private static IReadOnlyList<ClusterPartitionAssignment> AssignRoundRobin(
            IReadOnlyList<ClusterTopicMetadata> topics,
            IReadOnlyList<NodeRegistration> brokerNodes,
            ReplicationConfig replication)
        {
            var sortedNodes = brokerNodes.OrderBy(n => n.NodeId).ToList();
            int nodeCount = sortedNodes.Count;
            int rf = Math.Min(replication.ReplicationFactor, nodeCount);

            // Flatten all (topic, partition) pairs, sorted
            var allPartitions = topics
                .OrderBy(t => t.TopicName)
                .SelectMany(t => Enumerable.Range(0, t.PartitionCount)
                    .Select(p => (Topic: t.TopicName, Partition: p)))
                .ToList();

            var result = new List<ClusterPartitionAssignment>(allPartitions.Count);
            for (int i = 0; i < allPartitions.Count; i++)
            {
                var (topic, partition) = allPartitions[i];
                int leaderIdx = i % nodeCount;
                string leaderId = sortedNodes[leaderIdx].NodeId;

                var replicas = new List<string>(rf);
                for (int r = 0; r < rf; r++)
                    replicas.Add(sortedNodes[(leaderIdx + r) % nodeCount].NodeId);

                result.Add(new ClusterPartitionAssignment
                {
                    Topic = topic,
                    Partition = partition,
                    LeaderNodeId = leaderId,
                    ReplicaNodeIds = replicas,
                    IsrNodeIds = replicas // Initially, ISR = all replicas
                });
            }

            return result;
        }

        private static IReadOnlyList<ClusterPartitionAssignment> AssignRange(
            IReadOnlyList<ClusterTopicMetadata> topics,
            IReadOnlyList<NodeRegistration> brokerNodes,
            ReplicationConfig replication)
        {
            var sortedNodes = brokerNodes.OrderBy(n => n.NodeId).ToList();
            int nodeCount = sortedNodes.Count;
            int rf = Math.Min(replication.ReplicationFactor, nodeCount);

            var result = new List<ClusterPartitionAssignment>();

            foreach (var topic in topics.OrderBy(t => t.TopicName))
            {
                int pc = topic.PartitionCount;
                int rangeSize = pc / nodeCount;
                int extra = pc % nodeCount;
                int partitionIdx = 0;

                for (int n = 0; n < nodeCount && partitionIdx < pc; n++)
                {
                    int count = rangeSize + (n < extra ? 1 : 0);
                    for (int j = 0; j < count; j++)
                    {
                        string leaderId = sortedNodes[n].NodeId;
                        var replicas = new List<string>(rf);
                        for (int r = 0; r < rf; r++)
                            replicas.Add(sortedNodes[(n + r) % nodeCount].NodeId);

                        result.Add(new ClusterPartitionAssignment
                        {
                            Topic = topic.TopicName,
                            Partition = partitionIdx,
                            LeaderNodeId = leaderId,
                            ReplicaNodeIds = replicas,
                            IsrNodeIds = replicas
                        });
                        partitionIdx++;
                    }
                }
            }

            return result;
        }

        // ══════════════════════════════════════════════════════════════════
        // Helpers
        // ══════════════════════════════════════════════════════════════════

        /// <summary>
        /// Builds a replica list of size <paramref name="rf"/> starting from the leader,
        /// cycling through the sorted node list to ensure replicas are on different nodes.
        /// </summary>
        private static List<string> BuildReplicaList(string leaderId, List<string> nodeIds, int rf)
        {
            if (nodeIds.Count == 0 || leaderId == null) return new List<string>();

            var sorted = nodeIds.OrderBy(id => id).ToList();
            int leaderIdx = sorted.IndexOf(leaderId);
            if (leaderIdx < 0)
            {
                // Leader not in the node list (edge case) — just pick first N
                return sorted.Take(rf).ToList();
            }

            var replicas = new List<string>(rf);
            for (int r = 0; r < rf && r < sorted.Count; r++)
                replicas.Add(sorted[(leaderIdx + r) % sorted.Count]);

            return replicas;
        }
    }
}
