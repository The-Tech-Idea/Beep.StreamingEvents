using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    // GroupStatus, ConsumerMember, JoinGroupResult, HeartbeatResult, ClusterConsumerGroupInfo → EngineModels.cs

    // ══════════════════════════════════════════════════════════════════════════
    // ConsumerGroupCoordinator
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Manages consumer group membership, generation tracking, offset commits,
    /// and partition assignment rebalancing. Runs on the coordinator broker node
    /// for each group.
    /// </summary>
    public sealed class ConsumerGroupCoordinator : IAsyncDisposable
    {
        private readonly ClusterMetadataStore _metadata;
        private readonly GroupRebalanceProtocol _rebalanceProtocol;
        private readonly IConsumerOffsetStore _offsetStore;
        private readonly ILogger<ConsumerGroupCoordinator>? _logger;
        private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
        private readonly Action<ConsumerGroupState>? _beforeGroupHeartbeatSweep;
        public string LocalNodeId { get; }

        // groupId → group state
        private readonly ConcurrentDictionary<string, ConsumerGroupState> _groups = new();

        private CancellationTokenSource _cts;
        private Task _heartbeatMonitorTask;
        private bool _running;

        public ConsumerGroupCoordinator(
            ClusterMetadataStore metadata,
            GroupRebalanceProtocol rebalanceProtocol,
            string localNodeId,
            IConsumerOffsetStore offsetStore = null,
            ILogger<ConsumerGroupCoordinator>? logger = null,
            Func<TimeSpan, CancellationToken, Task>? delayAsync = null,
            Action<ConsumerGroupState>? beforeGroupHeartbeatSweep = null)
        {
            _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            _rebalanceProtocol = rebalanceProtocol ?? throw new ArgumentNullException(nameof(rebalanceProtocol));
            LocalNodeId = localNodeId ?? throw new ArgumentNullException(nameof(localNodeId));
            _offsetStore = offsetStore;
            _logger = logger;
            _delayAsync = delayAsync ?? Task.Delay;
            _beforeGroupHeartbeatSweep = beforeGroupHeartbeatSweep;
        }

        // ── Lifecycle ────────────────────────────────────────────────────

        public Task StartAsync(BeepStreamClusterConfig config, CancellationToken cancellationToken = default)
        {
            if (_running) return Task.CompletedTask;
            _running = true;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _heartbeatMonitorTask = RunHeartbeatMonitorAsync(config, _cts.Token);
            return Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (!_running) return;
            _running = false;
            _cts?.Cancel();
            try
            {
                if (_heartbeatMonitorTask != null)
                    await _heartbeatMonitorTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            _cts?.Dispose();
            _cts = null;
        }

        // ── Group Lifecycle ──────────────────────────────────────────────

        public Task<JoinGroupResult> JoinGroupAsync(
            string groupId,
            string consumerId,
            IReadOnlyList<string> subscribedTopics,
            CancellationToken cancellationToken = default)
        {
            var group = _groups.GetOrAdd(groupId, _ => new ConsumerGroupState { GroupId = groupId });

            lock (group)
            {
                var member = new ConsumerMember
                {
                    ConsumerId = consumerId,
                    SubscribedTopics = subscribedTopics ?? Array.Empty<string>(),
                    LastHeartbeat = DateTime.UtcNow
                };

                group.Members[consumerId] = member;

                if (group.LeaderConsumerId == null)
                    group.LeaderConsumerId = consumerId;

                // Trigger rebalance
                group.Status = GroupStatus.PreparingRebalance;
                group.Generation++;

                // Compute assignment
                var availablePartitions = GetAvailablePartitions(subscribedTopics);
                var members = group.Members.Values.ToList();
                var assignment = _rebalanceProtocol.Assign(members, availablePartitions, group.Strategy);

                group.Assignment.Clear();
                foreach (var kvp in assignment)
                    group.Assignment[kvp.Key] = kvp.Value;

                // Update member generations
                foreach (var m in group.Members.Values)
                    m.MemberGeneration = group.Generation;

                group.Status = GroupStatus.Stable;

                var myAssignment = assignment.TryGetValue(consumerId, out var a)
                    ? a
                    : Array.Empty<(string, int)>();

                return Task.FromResult(new JoinGroupResult
                {
                    Generation = group.Generation,
                    LeaderId = group.LeaderConsumerId,
                    AssignedPartitions = myAssignment,
                    GroupStatus = group.Status
                });
            }
        }

        public Task LeaveGroupAsync(
            string groupId,
            string consumerId,
            CancellationToken cancellationToken = default)
        {
            if (!_groups.TryGetValue(groupId, out var group)) return Task.CompletedTask;

            lock (group)
            {
                group.Members.Remove(consumerId);
                group.Assignment.Remove(consumerId);

                if (group.Members.Count == 0)
                {
                    group.Status = GroupStatus.Empty;
                    group.LeaderConsumerId = null;
                }
                else
                {
                    // Rebalance remaining members
                    if (group.LeaderConsumerId == consumerId)
                        group.LeaderConsumerId = group.Members.Keys.First();

                    TriggerGroupRebalance(group);
                }
            }

            return Task.CompletedTask;
        }

        public Task<HeartbeatResult> HeartbeatAsync(
            string groupId,
            string consumerId,
            int memberGeneration,
            CancellationToken cancellationToken = default)
        {
            if (!_groups.TryGetValue(groupId, out var group))
                return Task.FromResult(new HeartbeatResult { ShouldRejoin = true, CurrentGeneration = 0 });

            lock (group)
            {
                if (group.Members.TryGetValue(consumerId, out var member))
                {
                    member.LastHeartbeat = DateTime.UtcNow;

                    bool shouldRejoin = member.MemberGeneration != group.Generation;
                    return Task.FromResult(new HeartbeatResult
                    {
                        ShouldRejoin = shouldRejoin,
                        CurrentGeneration = group.Generation
                    });
                }
            }

            return Task.FromResult(new HeartbeatResult { ShouldRejoin = true, CurrentGeneration = group.Generation });
        }

        // ── Offset Management ────────────────────────────────────────────
        // Ownership: R3-P4-02 Rules O-1 through O-4.
        // All offset commits flow through this coordinator (Rule O-1).
        // The hot cache is updated before the durable store write (Rule O-2).
        // After restart the hot cache is empty; reads fall through to the durable store (Rule O-3, O-4).

        /// <summary>Maximum number of committed offset entries per group before eviction of stale entries.</summary>
        private const int MaxOffsetEntriesPerGroup = 10_000;

        public async Task CommitOffsetAsync(
            string groupId, string consumerId,
            string topic, int partition, long offset,
            CancellationToken cancellationToken = default)
        {
            var group = _groups.GetOrAdd(groupId, _ => new ConsumerGroupState { GroupId = groupId });
            lock (group)
            {
                group.CommittedOffsets[(topic, partition)] = offset;

                // Evict stale offset entries for partitions no longer assigned to any member
                if (group.CommittedOffsets.Count > MaxOffsetEntriesPerGroup)
                {
                    var assignedPartitions = new HashSet<(string, int)>(
                        group.Assignment.Values.SelectMany(a => a));
                    var staleKeys = group.CommittedOffsets.Keys
                        .Where(k => !assignedPartitions.Contains(k))
                        .ToList();
                    foreach (var key in staleKeys)
                        group.CommittedOffsets.Remove(key);
                }
            }
            if (_offsetStore is not null)
                await _offsetStore.CommitOffsetAsync(groupId, topic, partition, offset, cancellationToken).ConfigureAwait(false);
        }

        public async Task<long> FetchCommittedOffsetAsync(
            string groupId, string topic, int partition,
            CancellationToken cancellationToken = default)
        {
            if (_groups.TryGetValue(groupId, out var group))
            {
                lock (group)
                {
                    if (group.CommittedOffsets.TryGetValue((topic, partition), out var offset))
                        return offset;
                }
            }
            if (_offsetStore is not null)
                return await _offsetStore.FetchCommittedOffsetAsync(groupId, topic, partition, cancellationToken).ConfigureAwait(false);
            return -1L;
        }

        // ── Query ────────────────────────────────────────────────────────

        public ConsumerGroupState GetGroupState(string groupId)
        {
            _groups.TryGetValue(groupId, out var group);
            return group;
        }

        public IReadOnlyList<ClusterConsumerGroupInfo> GetAllGroups()
        {
            return _groups.Values.Select(g =>
            {
                lock (g)
                {
                    return new ClusterConsumerGroupInfo
                    {
                        GroupId = g.GroupId,
                        Status = g.Status,
                        Generation = g.Generation,
                        MemberCount = g.Members.Count,
                        CoordinatorNodeId = LocalNodeId
                    };
                }
            }).ToList();
        }

        public IReadOnlyList<(string topic, int partition, long offset)> GetGroupOffsets(string groupId)
        {
            if (!_groups.TryGetValue(groupId, out var group))
                return Array.Empty<(string, int, long)>();

            lock (group)
            {
                return group.CommittedOffsets
                    .Select(kvp => (kvp.Key.topic, kvp.Key.partition, kvp.Value))
                    .ToList();
            }
        }

        // ── Internal ─────────────────────────────────────────────────────

        private void TriggerGroupRebalance(ConsumerGroupState group)
        {
            // NOTE: This method is called inside a lock(group) block by all callers.
            // The lock is held for the entire rebalance computation to ensure atomicity
            // of generation increment + partition reassignment.
            group.Status = GroupStatus.PreparingRebalance;
            group.Generation++;

            var allTopics = group.Members.Values
                .SelectMany(m => m.SubscribedTopics ?? Enumerable.Empty<string>())
                .Distinct()
                .ToList();

            var availablePartitions = GetAvailablePartitions(allTopics);
            var members = group.Members.Values.ToList();
            var assignment = _rebalanceProtocol.Assign(members, availablePartitions, group.Strategy);

            group.Assignment.Clear();
            foreach (var kvp in assignment)
                group.Assignment[kvp.Key] = kvp.Value;

            foreach (var m in group.Members.Values)
                m.MemberGeneration = group.Generation;

            group.Status = GroupStatus.Stable;
        }

        private IReadOnlyList<(string topic, int partition)> GetAvailablePartitions(IReadOnlyList<string> topics)
        {
            var partitions = new List<(string topic, int partition)>();
            foreach (var topic in topics ?? Enumerable.Empty<string>())
            {
                var topicMeta = _metadata.GetTopic(topic);
                if (topicMeta != null)
                {
                    for (int p = 0; p < topicMeta.PartitionCount; p++)
                        partitions.Add((topic, p));
                }
            }
            return partitions;
        }

        private async Task RunHeartbeatMonitorAsync(BeepStreamClusterConfig config, CancellationToken ct)
        {
            var interval = config?.ConsumerHeartbeatInterval ?? TimeSpan.FromSeconds(3);
            var sessionTimeout = config?.SessionTimeout ?? TimeSpan.FromSeconds(30);

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await _delayAsync(interval, ct).ConfigureAwait(false);

                    foreach (var group in _groups.Values)
                    {
                        _beforeGroupHeartbeatSweep?.Invoke(group);

                        List<string> deadMembers = null;

                        lock (group)
                        {
                            if (group.Status == GroupStatus.Dead || group.Status == GroupStatus.Empty)
                                continue;

                            var now = DateTime.UtcNow;
                            foreach (var member in group.Members.Values)
                            {
                                if (now - member.LastHeartbeat > sessionTimeout)
                                {
                                    deadMembers ??= new List<string>();
                                    deadMembers.Add(member.ConsumerId);
                                }
                            }
                        }

                        if (deadMembers != null && deadMembers.Count > 0)
                        {
                            lock (group)
                            {
                                foreach (var dead in deadMembers)
                                {
                                    group.Members.Remove(dead);
                                    group.Assignment.Remove(dead);
                                }

                                if (group.Members.Count == 0)
                                {
                                    group.Status = GroupStatus.Empty;
                                    group.LeaderConsumerId = null;
                                }
                                else
                                {
                                    if (deadMembers.Contains(group.LeaderConsumerId))
                                        group.LeaderConsumerId = group.Members.Keys.First();
                                    TriggerGroupRebalance(group);
                                }
                            }
                        }
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _logger?.LogWarning(
                        ex,
                        "Consumer group heartbeat monitor failed; retrying after {ConsumerHeartbeatInterval}.",
                        interval);
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await StopAsync().ConfigureAwait(false);
        }

        // ── Internal State Class ─────────────────────────────────────────

        public sealed class ConsumerGroupState
        {
            public string GroupId { get; init; }
            public int Generation { get; set; }
            public string LeaderConsumerId { get; set; }
            public GroupStatus Status { get; set; } = GroupStatus.Empty;
            /// <summary>Assignment strategy for partition rebalancing. Default: RoundRobin.</summary>
            public AssignmentStrategy Strategy { get; set; } = AssignmentStrategy.RoundRobin;
            public Dictionary<string, ConsumerMember> Members { get; } = new();
            public Dictionary<(string topic, int partition), long> CommittedOffsets { get; } = new();
            public Dictionary<string, IReadOnlyList<(string topic, int partition)>> Assignment { get; } = new();
        }
    }
}
