using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ══════════════════════════════════════════════════════════════════════════
    // Supporting DTOs
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>Result of a replication attempt for a batch of messages.</summary>
    public sealed class ReplicationResult
    {
        public bool Success { get; init; }
        public int AcksReceived { get; init; }
        public int AcksRequired { get; init; }
        public long HighWatermark { get; init; }
        public string FailureReason { get; init; }
    }

    /// <summary>Lag info for a single follower on a single partition.</summary>
    public sealed class ReplicationLag
    {
        public string FollowerId { get; init; }
        public string Topic { get; init; }
        public int Partition { get; init; }
        public long LeaderOffset { get; init; }
        public long FollowerOffset { get; init; }
        public long LagMessages => LeaderOffset - FollowerOffset;
        public TimeSpan LagTime { get; init; }
        public bool InSync { get; init; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ReplicationManager
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Delegate that writes replicated messages to a follower node's storage.
    /// Parameters: followerId, topic, partition, messages, cancellationToken → success.
    /// Wired by the cluster in Phase 4/5 to the actual storage transport.
    /// </summary>
    public delegate Task<bool> ReplicaWriteDelegate(
        string followerId, string topic, int partition,
        IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken);

    /// <summary>
    /// Manages outbound replication from leader partitions.
    /// Runs on every broker node. For each partition this node leads,
    /// pushes new events to follower nodes and tracks ISR membership.
    /// </summary>
    public sealed class ReplicationManager : IAsyncDisposable
    {
        private readonly ClusterMetadataStore _metadata;
        private readonly ReplicaWriteDelegate _replicaWriter;
        private readonly ReplicationConfig _replicationConfig;
        private readonly ILogger<ReplicationManager>? _logger;
        private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

        public string LocalNodeId { get; }

        // (topic, partition) → ISR set
        private readonly ConcurrentDictionary<string, HashSet<string>> _isr = new();
        // (topic, partition) → high watermark
        private readonly ConcurrentDictionary<string, long> _highWatermarks = new();
        // (topic, partition, followerId) → follower offset
        private readonly ConcurrentDictionary<string, long> _followerOffsets = new();
        // (topic, partition, followerId) → last fetch time
        private readonly ConcurrentDictionary<string, DateTime> _followerLastFetch = new();

        private CancellationTokenSource _cts;
        private Task _isrMonitorTask;
        private bool _running;

        public ReplicationManager(
            ClusterMetadataStore metadata,
            ReplicaWriteDelegate replicaWriter,
            ReplicationConfig replicationConfig,
            string localNodeId,
            ILogger<ReplicationManager>? logger = null,
            Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
        {
            _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            _replicaWriter = replicaWriter ?? throw new ArgumentNullException(nameof(replicaWriter));
            _replicationConfig = replicationConfig ?? throw new ArgumentNullException(nameof(replicationConfig));
            LocalNodeId = localNodeId ?? throw new ArgumentNullException(nameof(localNodeId));
            _logger = logger;
            _delayAsync = delayAsync ?? Task.Delay;
        }

        // ── Lifecycle ────────────────────────────────────────────────────

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (_running) return Task.CompletedTask;
            _running = true;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _isrMonitorTask = RunIsrMonitorAsync(_cts.Token);
            return Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (!_running) return;
            _running = false;
            _cts?.Cancel();
            try
            {
                if (_isrMonitorTask != null)
                    await _isrMonitorTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            _cts?.Dispose();
            _cts = null;
        }

        // ── Replication Control ──────────────────────────────────────────

        /// <summary>
        /// Called by the leader node after a successful local write.
        /// Replicates the messages to followers based on <see cref="AcksMode"/>.
        /// </summary>
        public async Task<ReplicationResult> ReplicateAsync(
            string topic,
            int partition,
            IReadOnlyList<StoredMessage> messages,
            CancellationToken cancellationToken = default)
        {
            if (messages == null || messages.Count == 0)
                return new ReplicationResult { Success = true, AcksReceived = 1, AcksRequired = 1, HighWatermark = GetHighWatermark(topic, partition) };

            var assignment = _metadata.GetPartitionAssignment(topic, partition);
            if (assignment == null)
                return new ReplicationResult { Success = true, AcksReceived = 1, AcksRequired = 1, HighWatermark = 0 };

            var followers = (assignment.ReplicaNodeIds ?? Array.Empty<string>())
                .Where(id => id != LocalNodeId)
                .ToList();

            if (followers.Count == 0)
            {
                // Single-node cluster — no replication needed
                long hw = messages[^1].Offset;
                SetHighWatermark(topic, partition, hw);
                return new ReplicationResult { Success = true, AcksReceived = 1, AcksRequired = 1, HighWatermark = hw };
            }

            var acks = _replicationConfig.DefaultAcks;

            if (acks == AcksMode.None)
            {
                // Fire-and-forget
                _ = Task.Run(() => ReplicateToFollowersAsync(topic, partition, messages, followers, CancellationToken.None));
                long hw = messages[^1].Offset;
                SetHighWatermark(topic, partition, hw);
                return new ReplicationResult { Success = true, AcksReceived = 1, AcksRequired = 1, HighWatermark = hw };
            }

            if (acks == AcksMode.Leader)
            {
                // Leader already committed — fire-and-forget replication, return success
                _ = Task.Run(() => ReplicateToFollowersAsync(topic, partition, messages, followers, CancellationToken.None));
                long hw = messages[^1].Offset;
                SetHighWatermark(topic, partition, hw);
                return new ReplicationResult { Success = true, AcksReceived = 1, AcksRequired = 1, HighWatermark = hw };
            }

            // AcksMode.All — wait for ISR acks
            int required = Math.Max(_replicationConfig.MinInSyncReplicas - 1, 0); // -1 because leader counts
            var isrFollowers = GetISR(topic, partition).Where(id => id != LocalNodeId).ToList();

            var ackTasks = isrFollowers.Select(followerId =>
                ReplicateToOneFollowerAsync(topic, partition, messages, followerId, cancellationToken)).ToList();

            var completed = await Task.WhenAll(ackTasks).ConfigureAwait(false);
            int acksReceived = completed.Count(ok => ok) + 1; // +1 for leader

            bool success = acksReceived >= _replicationConfig.MinInSyncReplicas;

            long highWatermark = success ? messages[^1].Offset : GetHighWatermark(topic, partition);
            if (success) SetHighWatermark(topic, partition, highWatermark);

            return new ReplicationResult
            {
                Success = success,
                AcksReceived = acksReceived,
                AcksRequired = _replicationConfig.MinInSyncReplicas,
                HighWatermark = highWatermark,
                FailureReason = success ? null : $"Only {acksReceived}/{_replicationConfig.MinInSyncReplicas} acks received"
            };
        }

        // ── ISR Management ───────────────────────────────────────────────

        public IReadOnlyList<string> GetISR(string topic, int partition)
        {
            var key = PartKey(topic, partition);
            if (_isr.TryGetValue(key, out var set))
            {
                lock (set) return set.ToList();
            }

            // Initialize ISR from metadata
            var assignment = _metadata.GetPartitionAssignment(topic, partition);
            if (assignment?.IsrNodeIds != null)
            {
                var newSet = new HashSet<string>(assignment.IsrNodeIds);
                _isr[key] = newSet;
                return newSet.ToList();
            }

            return Array.Empty<string>();
        }

        public void ShrinkISR(string topic, int partition, string followerId, string reason)
        {
            var key = PartKey(topic, partition);
            if (_isr.TryGetValue(key, out var set))
            {
                lock (set) set.Remove(followerId);
            }

            // Update metadata
            var assignment = _metadata.GetPartitionAssignment(topic, partition);
            if (assignment != null)
            {
                var newIsr = (assignment.IsrNodeIds ?? Array.Empty<string>())
                    .Where(id => id != followerId).ToList();
                _metadata.SetPartitionAssignment(new ClusterPartitionAssignment
                {
                    Topic = assignment.Topic,
                    Partition = assignment.Partition,
                    LeaderNodeId = assignment.LeaderNodeId,
                    ReplicaNodeIds = assignment.ReplicaNodeIds,
                    IsrNodeIds = newIsr
                });
            }
        }

        public void ExpandISR(string topic, int partition, string followerId)
        {
            var key = PartKey(topic, partition);
            var set = _isr.GetOrAdd(key, _ => new HashSet<string>());
            lock (set) set.Add(followerId);

            // Update metadata
            var assignment = _metadata.GetPartitionAssignment(topic, partition);
            if (assignment != null)
            {
                var newIsr = new List<string>(assignment.IsrNodeIds ?? Array.Empty<string>());
                if (!newIsr.Contains(followerId)) newIsr.Add(followerId);
                _metadata.SetPartitionAssignment(new ClusterPartitionAssignment
                {
                    Topic = assignment.Topic,
                    Partition = assignment.Partition,
                    LeaderNodeId = assignment.LeaderNodeId,
                    ReplicaNodeIds = assignment.ReplicaNodeIds,
                    IsrNodeIds = newIsr
                });
            }
        }

        // ── Metrics ──────────────────────────────────────────────────────

        public ReplicationLag GetReplicationLag(string topic, int partition, string followerId)
        {
            var leaderOffset = GetHighWatermark(topic, partition);
            var followerKey = FollowerKey(topic, partition, followerId);
            _followerOffsets.TryGetValue(followerKey, out var followerOffset);
            _followerLastFetch.TryGetValue(followerKey, out var lastFetch);
            var isr = GetISR(topic, partition);

            return new ReplicationLag
            {
                FollowerId = followerId,
                Topic = topic,
                Partition = partition,
                LeaderOffset = leaderOffset,
                FollowerOffset = followerOffset,
                LagTime = lastFetch == default ? TimeSpan.Zero : DateTime.UtcNow - lastFetch,
                InSync = isr.Contains(followerId)
            };
        }

        public long GetHighWatermark(string topic, int partition)
        {
            _highWatermarks.TryGetValue(PartKey(topic, partition), out var hw);
            return hw;
        }

        /// <summary>
        /// Called by ReplicaFetcher on the leader side to acknowledge a follower's offset.
        /// </summary>
        public void AcknowledgeFollowerOffset(string topic, int partition, string followerId, long offset)
        {
            var followerKey = FollowerKey(topic, partition, followerId);
            _followerOffsets[followerKey] = offset;
            _followerLastFetch[followerKey] = DateTime.UtcNow;
        }

        // ── Internal ─────────────────────────────────────────────────────

        private void SetHighWatermark(string topic, int partition, long offset)
        {
            _highWatermarks.AddOrUpdate(PartKey(topic, partition), offset, (_, old) => Math.Max(old, offset));
        }

        private async Task ReplicateToFollowersAsync(
            string topic, int partition,
            IReadOnlyList<StoredMessage> messages,
            List<string> followers,
            CancellationToken ct)
        {
            var tasks = followers.Select(f => ReplicateToOneFollowerAsync(topic, partition, messages, f, ct));
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }

        private async Task<bool> ReplicateToOneFollowerAsync(
            string topic, int partition,
            IReadOnlyList<StoredMessage> messages,
            string followerId,
            CancellationToken ct)
        {
            try
            {
                var success = await _replicaWriter(followerId, topic, partition, messages, ct)
                    .ConfigureAwait(false);
                if (success)
                    AcknowledgeFollowerOffset(topic, partition, followerId, messages[^1].Offset);
                return success;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Background loop that checks ISR membership based on lag.</summary>
        private async Task RunIsrMonitorAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await _delayAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

                    // Check all partition assignments where this node is leader
                    var myAssignments = _metadata.GetNodeAssignments(LocalNodeId)
                        .Where(a => a.LeaderNodeId == LocalNodeId);

                    foreach (var a in myAssignments)
                    {
                        var followers = (a.ReplicaNodeIds ?? Array.Empty<string>())
                            .Where(id => id != LocalNodeId);

                        foreach (var followerId in followers)
                        {
                            var followerKey = FollowerKey(a.Topic, a.Partition, followerId);
                            _followerLastFetch.TryGetValue(followerKey, out var lastFetch);

                            if (lastFetch != default &&
                                DateTime.UtcNow - lastFetch > _replicationConfig.ReplicaLagMaxTime)
                            {
                                // Follower is lagging — shrink ISR
                                ShrinkISR(a.Topic, a.Partition, followerId,
                                    $"No fetch for {(DateTime.UtcNow - lastFetch).TotalSeconds:F0}s");
                            }
                            else if (lastFetch != default)
                            {
                                // Check if follower has caught up
                                _followerOffsets.TryGetValue(followerKey, out var fOffset);
                                var hw = GetHighWatermark(a.Topic, a.Partition);
                                if (fOffset >= hw)
                                    ExpandISR(a.Topic, a.Partition, followerId);
                            }
                        }
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _logger?.LogWarning(
                        ex,
                        "Replication ISR monitor failed; retrying after {IsrMonitorInterval}.",
                        TimeSpan.FromSeconds(5));
                }
            }
        }

        private static string PartKey(string topic, int partition) => $"{topic}|{partition}";
        private static string FollowerKey(string topic, int partition, string followerId) => $"{topic}|{partition}|{followerId}";

        public async ValueTask DisposeAsync()
        {
            await StopAsync().ConfigureAwait(false);
        }
    }
}
