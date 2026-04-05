using System;
using System.Collections.Generic;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ══════════════════════════════════════════════════════════════════════════
    // Supporting DTOs
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>Result of a cooperative (incremental) rebalance.</summary>
    public sealed class CooperativeRebalanceResult
    {
        public Dictionary<string, IReadOnlyList<(string topic, int partition)>> Revocations { get; init; }
        public Dictionary<string, IReadOnlyList<(string topic, int partition)>> NewAssignments { get; init; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // GroupRebalanceProtocol
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Stateless computation: takes consumer group members + available partitions,
    /// returns a balanced assignment. Supports RoundRobin, Range, and Sticky strategies.
    /// </summary>
    public sealed class GroupRebalanceProtocol
    {
        /// <summary>
        /// Compute partition assignment for a consumer group (eager / stop-the-world).
        /// </summary>
        public Dictionary<string, IReadOnlyList<(string topic, int partition)>> Assign(
            IReadOnlyList<ConsumerMember> members,
            IReadOnlyList<(string topic, int partition)> availablePartitions,
            AssignmentStrategy strategy)
        {
            if (members == null || members.Count == 0)
                return new Dictionary<string, IReadOnlyList<(string topic, int partition)>>();

            if (availablePartitions == null || availablePartitions.Count == 0)
                return members.ToDictionary(
                    m => m.ConsumerId,
                    _ => (IReadOnlyList<(string topic, int partition)>)Array.Empty<(string, int)>());

            return strategy switch
            {
                AssignmentStrategy.Range => AssignRange(members, availablePartitions),
                AssignmentStrategy.RoundRobin => AssignRoundRobin(members, availablePartitions),
                AssignmentStrategy.Sticky => AssignSticky(members, availablePartitions, null),
                // CooperativeSticky uses Sticky for the ideal-state computation;
                // callers that want incremental delta should invoke CooperativeAssign directly.
                AssignmentStrategy.CooperativeSticky => AssignSticky(members, availablePartitions, null),
                _ => AssignRoundRobin(members, availablePartitions)
            };
        }

        /// <summary>
        /// Compute cooperative (incremental) rebalance — only revoke/assign the delta.
        /// </summary>
        public CooperativeRebalanceResult CooperativeAssign(
            Dictionary<string, IReadOnlyList<(string topic, int partition)>> currentAssignment,
            IReadOnlyList<ConsumerMember> members,
            IReadOnlyList<(string topic, int partition)> availablePartitions,
            AssignmentStrategy strategy)
        {
            var ideal = Assign(members, availablePartitions, strategy);

            var revocations = new Dictionary<string, IReadOnlyList<(string topic, int partition)>>();
            var additions = new Dictionary<string, IReadOnlyList<(string topic, int partition)>>();

            currentAssignment ??= new Dictionary<string, IReadOnlyList<(string topic, int partition)>>();

            foreach (var memberId in members.Select(m => m.ConsumerId))
            {
                var current = currentAssignment.TryGetValue(memberId, out var c) ? c.ToHashSet() : new HashSet<(string, int)>();
                var target = ideal.TryGetValue(memberId, out var t) ? t.ToHashSet() : new HashSet<(string, int)>();

                var toRevoke = current.Except(target).ToList();
                var toAdd = target.Except(current).ToList();

                if (toRevoke.Count > 0) revocations[memberId] = toRevoke;
                if (toAdd.Count > 0) additions[memberId] = toAdd;
            }

            // Handle removed consumers — revoke all their partitions
            foreach (var kvp in currentAssignment)
            {
                if (!members.Any(m => m.ConsumerId == kvp.Key) && kvp.Value.Count > 0)
                    revocations[kvp.Key] = kvp.Value.ToList();
            }

            return new CooperativeRebalanceResult
            {
                Revocations = revocations,
                NewAssignments = additions
            };
        }

        // ══════════════════════════════════════════════════════════════════
        // Strategy Implementations
        // ══════════════════════════════════════════════════════════════════

        private static Dictionary<string, IReadOnlyList<(string topic, int partition)>> AssignRoundRobin(
            IReadOnlyList<ConsumerMember> members,
            IReadOnlyList<(string topic, int partition)> partitions)
        {
            var sorted = partitions.OrderBy(p => p.topic).ThenBy(p => p.partition).ToList();
            var consumers = members.OrderBy(m => m.ConsumerId).ToList();
            int count = consumers.Count;

            var result = consumers.ToDictionary(
                m => m.ConsumerId,
                _ => (List<(string topic, int partition)>)new List<(string, int)>());

            for (int i = 0; i < sorted.Count; i++)
            {
                // Only assign if consumer subscribes to this topic
                var partition = sorted[i];
                var consumer = FindSubscribedConsumer(consumers, partition.topic, i, count);
                if (consumer != null)
                    result[consumer.ConsumerId].Add(partition);
            }

            return result.ToDictionary(
                kvp => kvp.Key,
                kvp => (IReadOnlyList<(string topic, int partition)>)kvp.Value);
        }

        private static Dictionary<string, IReadOnlyList<(string topic, int partition)>> AssignRange(
            IReadOnlyList<ConsumerMember> members,
            IReadOnlyList<(string topic, int partition)> partitions)
        {
            var result = members.ToDictionary(
                m => m.ConsumerId,
                _ => (List<(string topic, int partition)>)new List<(string, int)>());

            // Group partitions by topic
            var byTopic = partitions.GroupBy(p => p.topic).OrderBy(g => g.Key);

            foreach (var topicGroup in byTopic)
            {
                var topic = topicGroup.Key;
                var topicPartitions = topicGroup.OrderBy(p => p.partition).ToList();

                // Get consumers subscribed to this topic
                var subscribedConsumers = members
                    .Where(m => m.SubscribedTopics == null || m.SubscribedTopics.Count == 0 || m.SubscribedTopics.Contains(topic))
                    .OrderBy(m => m.ConsumerId)
                    .ToList();

                if (subscribedConsumers.Count == 0) continue;

                int pc = topicPartitions.Count;
                int cc = subscribedConsumers.Count;
                int rangeSize = pc / cc;
                int extra = pc % cc;
                int idx = 0;

                for (int c = 0; c < cc && idx < pc; c++)
                {
                    int count = rangeSize + (c < extra ? 1 : 0);
                    for (int j = 0; j < count && idx < pc; j++)
                    {
                        result[subscribedConsumers[c].ConsumerId].Add(topicPartitions[idx]);
                        idx++;
                    }
                }
            }

            return result.ToDictionary(
                kvp => kvp.Key,
                kvp => (IReadOnlyList<(string topic, int partition)>)kvp.Value);
        }

        private static Dictionary<string, IReadOnlyList<(string topic, int partition)>> AssignSticky(
            IReadOnlyList<ConsumerMember> members,
            IReadOnlyList<(string topic, int partition)> partitions,
            Dictionary<string, IReadOnlyList<(string topic, int partition)>> previousAssignment)
        {
            // Start with round-robin as baseline
            var ideal = AssignRoundRobin(members, partitions);

            if (previousAssignment == null || previousAssignment.Count == 0)
                return ideal;

            // Try to keep existing assignments stable
            var result = members.ToDictionary(
                m => m.ConsumerId,
                _ => new List<(string topic, int partition)>());

            var assigned = new HashSet<(string, int)>();
            var memberIds = members.Select(m => m.ConsumerId).ToHashSet();

            // Phase 1: Keep existing valid assignments
            foreach (var kvp in previousAssignment)
            {
                if (!memberIds.Contains(kvp.Key)) continue;
                foreach (var p in kvp.Value)
                {
                    if (!assigned.Contains(p) && partitions.Contains(p))
                    {
                        result[kvp.Key].Add(p);
                        assigned.Add(p);
                    }
                }
            }

            // Phase 2: Assign remaining partitions using round-robin
            var unassigned = partitions.Where(p => !assigned.Contains(p)).ToList();
            var consumers = members.OrderBy(m => m.ConsumerId).ToList();
            int idx = 0;
            foreach (var p in unassigned)
            {
                // Find the consumer with fewest assignments
                var target = consumers.OrderBy(c => result[c.ConsumerId].Count).First();
                result[target.ConsumerId].Add(p);
                idx++;
            }

            return result.ToDictionary(
                kvp => kvp.Key,
                kvp => (IReadOnlyList<(string topic, int partition)>)kvp.Value);
        }

        // ══════════════════════════════════════════════════════════════════
        // Helpers
        // ══════════════════════════════════════════════════════════════════

        private static ConsumerMember FindSubscribedConsumer(
            List<ConsumerMember> consumers, string topic, int index, int count)
        {
            // Starting from index % count, find first consumer subscribed to the topic
            for (int attempt = 0; attempt < count; attempt++)
            {
                var consumer = consumers[(index + attempt) % count];
                if (consumer.SubscribedTopics == null ||
                    consumer.SubscribedTopics.Count == 0 ||
                    consumer.SubscribedTopics.Contains(topic))
                {
                    return consumer;
                }
            }
            return null;
        }
    }
}
