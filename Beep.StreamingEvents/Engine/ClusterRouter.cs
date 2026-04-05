using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Routes publish, consume, and admin operations to the correct node(s)
    /// based on partition assignment metadata. This is the API surface that
    /// <see cref="BeepStreamingCluster"/> delegates to.
    /// </summary>
    public sealed class ClusterRouter
    {
        private readonly ClusterMetadataStore _metadata;
        private readonly ConcurrentDictionary<string, BeepStreamingNode> _nodes;
        private readonly ConcurrentDictionary<string, ConsumerGroupCoordinator> _groupCoordinators;

        public ClusterRouter(
            ClusterMetadataStore metadata,
            ConcurrentDictionary<string, BeepStreamingNode> nodes,
            ConcurrentDictionary<string, ConsumerGroupCoordinator> groupCoordinators = null)
        {
            _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
            _groupCoordinators = groupCoordinators ?? new ConcurrentDictionary<string, ConsumerGroupCoordinator>();
        }

        // ── Publish ───────────────────────────────────────────────────────

        /// <summary>
        /// Route a publish to the partition leader.
        /// Partition is resolved from <c>envelope.PartitionKey</c> or explicit partition.
        /// </summary>
        public Task<PublishResult> PublishAsync<TPayload>(
            EventEnvelope<TPayload> envelope,
            int? explicitPartition = null,
            CancellationToken cancellationToken = default)
        {
            var topic = envelope.Topic;
            var topicMeta = _metadata.GetTopic(topic);
            if (topicMeta == null)
            {
                // Fallback: route to any running node (topic may be auto-created)
                var fallback = GetAnyRunningNode();
                return fallback.CoordinatorCore.PublishAsync(envelope, cancellationToken);
            }

            int partition = explicitPartition
                ?? ResolvePartition(envelope.PartitionKey, topicMeta.PartitionCount);

            var assignment = _metadata.GetPartitionAssignment(topic, partition);
            if (assignment?.LeaderNodeId != null && _nodes.TryGetValue(assignment.LeaderNodeId, out var leaderNode))
            {
                return leaderNode.CoordinatorCore.PublishAsync(envelope, cancellationToken);
            }

            // Fallback if no assignment yet
            var node = GetAnyRunningNode();
            return node.CoordinatorCore.PublishAsync(envelope, cancellationToken);
        }

        /// <summary>
        /// Batch publish — group events by partition and send each batch to its leader.
        /// </summary>
        public async Task PublishBatchAsync<TPayload>(
            string topic,
            IReadOnlyList<EventEnvelope<TPayload>> envelopes,
            CancellationToken cancellationToken = default)
        {
            var topicMeta = _metadata.GetTopic(topic);
            if (topicMeta == null)
            {
                // Send all to fallback node
                var fallback = GetAnyRunningNode();
                foreach (var env in envelopes)
                    await fallback.CoordinatorCore.PublishAsync(env, cancellationToken).ConfigureAwait(false);
                return;
            }

            // Group by partition
            var grouped = envelopes.GroupBy(e =>
                ResolvePartition(e.PartitionKey, topicMeta.PartitionCount));

            var tasks = grouped.Select(async group =>
            {
                var assignment = _metadata.GetPartitionAssignment(topic, group.Key);
                var node = (assignment?.LeaderNodeId != null &&
                            _nodes.TryGetValue(assignment.LeaderNodeId, out var leader))
                    ? leader
                    : GetAnyRunningNode();

                foreach (var env in group)
                {
                    await node.CoordinatorCore.PublishAsync(env, cancellationToken).ConfigureAwait(false);
                }
            });

            await Task.WhenAll(tasks).ConfigureAwait(false);
        }

        // ── Consume (Consumer Group) ──────────────────────────────────────

        /// <summary>
        /// Join a consumer group and start consuming. Merges assigned partition
        /// streams into a single <see cref="IAsyncEnumerable{T}"/>.
        /// </summary>
        public async IAsyncEnumerable<ReceivedEvent<TPayload>> ConsumeGroupAsync<TPayload>(
            string topic,
            string groupId,
            string consumerId,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            // 1. Resolve the canonical group coordinator through metadata ownership
            var coordinatorNodeId = _metadata.GetOrAssignGroupCoordinator(groupId);

            // 2. Join group → get assigned partitions
            JoinGroupResult joinResult = null;
            if (_groupCoordinators.TryGetValue(coordinatorNodeId, out var gc))
            {
                joinResult = await gc.JoinGroupAsync(groupId, consumerId,
                    new[] { topic }, cancellationToken).ConfigureAwait(false);
            }

            if (joinResult == null || joinResult.AssignedPartitions.Count == 0)
            {
                // No partitions assigned — consume from default node
                var fallback = GetAnyRunningNode();
                var sub = new SubscriptionDescriptor
                {
                    TopicName = topic,
                    GroupPolicy = new ConsumerGroupPolicy { GroupId = groupId }
                };

                await foreach (var evt in fallback.CoordinatorCore.StreamAsync<TPayload>(
                    sub, cancellationToken: cancellationToken).ConfigureAwait(false))
                {
                    yield return evt;
                }
                yield break;
            }

            // 3. Merge partition streams
            var channel = Channel.CreateUnbounded<ReceivedEvent<TPayload>>();

            var partitionTasks = joinResult.AssignedPartitions.Select(async p =>
            {
                var assignment = _metadata.GetPartitionAssignment(p.topic, p.partition);
                var node = (assignment?.LeaderNodeId != null &&
                            _nodes.TryGetValue(assignment.LeaderNodeId, out var leader))
                    ? leader
                    : GetAnyRunningNode();

                var sub = new SubscriptionDescriptor
                {
                    TopicName = p.topic,
                    GroupPolicy = new ConsumerGroupPolicy { GroupId = groupId }
                };

                try
                {
                    await foreach (var evt in node.CoordinatorCore.StreamAsync<TPayload>(
                        sub, cancellationToken: cancellationToken).ConfigureAwait(false))
                    {
                        await channel.Writer.WriteAsync(evt, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) { }
            }).ToList();

            _ = Task.WhenAll(partitionTasks).ContinueWith(
                _ => channel.Writer.TryComplete(), cancellationToken);

            await foreach (var evt in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return evt;
            }
        }

        // ── Consume (Direct Partition) ────────────────────────────────────

        /// <summary>
        /// Direct partition consume — routes to the partition leader, no consumer group.
        /// </summary>
        public async IAsyncEnumerable<ReceivedEvent<TPayload>> ConsumePartitionAsync<TPayload>(
            string topic,
            int partition,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var assignment = _metadata.GetPartitionAssignment(topic, partition);
            var node = (assignment?.LeaderNodeId != null &&
                        _nodes.TryGetValue(assignment.LeaderNodeId, out var leader))
                ? leader
                : GetAnyRunningNode();

            var sub = new SubscriptionDescriptor
            {
                TopicName = topic
            };

            await foreach (var evt in node.CoordinatorCore.StreamAsync<TPayload>(
                sub, cancellationToken: cancellationToken).ConfigureAwait(false))
            {
                yield return evt;
            }
        }

        // ── Partition Resolution ──────────────────────────────────────────

        /// <summary>
        /// Consistent hash-based partition resolution.
        /// Null/empty keys get random partition assignment.
        /// </summary>
        public static int ResolvePartition(string key, int partitionCount)
        {
            if (partitionCount <= 0) return 0;

            if (string.IsNullOrEmpty(key))
                return Random.Shared.Next(partitionCount);

            // Simple hash for consistent distribution
            uint hash = 0;
            foreach (char c in key)
            {
                hash = hash * 31 + c;
            }
            return (int)(hash % (uint)partitionCount);
        }

        // ── Helpers ───────────────────────────────────────────────────────

        private BeepStreamingNode GetAnyRunningNode()
        {
            var running = _nodes.Values.FirstOrDefault(n => n.Status == NodeStatus.Running);
            if (running != null) return running;
            if (_nodes.Count > 0) return _nodes.Values.First();
            throw new InvalidOperationException("No nodes available in the cluster.");
        }
    }
}
