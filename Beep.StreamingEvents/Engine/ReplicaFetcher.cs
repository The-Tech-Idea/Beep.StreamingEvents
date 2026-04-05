using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ══════════════════════════════════════════════════════════════════════════
    // Supporting DTOs
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>Status of a single replica fetch loop.</summary>
    public sealed class ReplicaFetchStatus
    {
        public string Topic { get; init; }
        public int Partition { get; init; }
        public string LeaderNodeId { get; init; }
        public long LocalOffset { get; init; }
        public long LeaderHighWatermark { get; init; }
        public long Lag => LeaderHighWatermark - LocalOffset;
        public bool Active { get; init; }
        public DateTime LastFetchTime { get; init; }
    }

    /// <summary>
    /// Delegate that reads messages from a leader node's storage.
    /// Parameters: leaderNodeId, topic, partition, fromOffset, maxCount, ct → messages.
    /// </summary>
    public delegate Task<IReadOnlyList<StoredMessage>> ReplicaReadDelegate(
        string leaderNodeId, string topic, int partition,
        long fromOffset, int maxCount, CancellationToken cancellationToken);

    /// <summary>
    /// Delegate that writes fetched messages to local storage.
    /// Parameters: topic, partition, messages, ct → highestOffsetWritten.
    /// </summary>
    public delegate Task<long> LocalStorageWriteDelegate(
        string topic, int partition,
        IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken);

    // ══════════════════════════════════════════════════════════════════════════
    // ReplicaFetcher
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Runs on follower nodes. For each partition this node follows,
    /// continuously fetches events from the leader and writes to local storage.
    /// </summary>
    public sealed class ReplicaFetcher : IAsyncDisposable
    {
        private readonly ClusterMetadataStore _metadata;
        private readonly ReplicaReadDelegate _leaderReader;
        private readonly LocalStorageWriteDelegate _localWriter;

        public string LocalNodeId { get; }

        // (topic|partition) → running fetch task + cts
        private readonly ConcurrentDictionary<string, FetchLoop> _fetchLoops = new();
        private bool _running;

        private const int FetchBatchSize = 100;
        private static readonly TimeSpan InitialBackoff = TimeSpan.FromMilliseconds(100);
        private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan FetchInterval = TimeSpan.FromMilliseconds(100);

        public ReplicaFetcher(
            ClusterMetadataStore metadata,
            ReplicaReadDelegate leaderReader,
            LocalStorageWriteDelegate localWriter,
            string localNodeId)
        {
            _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            _leaderReader = leaderReader ?? throw new ArgumentNullException(nameof(leaderReader));
            _localWriter = localWriter ?? throw new ArgumentNullException(nameof(localWriter));
            LocalNodeId = localNodeId ?? throw new ArgumentNullException(nameof(localNodeId));
        }

        // ── Lifecycle ────────────────────────────────────────────────────

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (_running) return Task.CompletedTask;
            _running = true;

            // Listen for metadata changes (leader changes, reassignments)
            _metadata.MetadataChanged += OnMetadataChanged;

            // Start fetch loops for partitions already assigned
            var myAssignments = _metadata.GetNodeAssignments(LocalNodeId)
                .Where(a => a.LeaderNodeId != LocalNodeId &&
                            a.ReplicaNodeIds != null &&
                            a.ReplicaNodeIds.Contains(LocalNodeId));

            foreach (var a in myAssignments)
                StartFetchPartition(a.Topic, a.Partition, a.LeaderNodeId);

            return Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (!_running) return;
            _running = false;

            _metadata.MetadataChanged -= OnMetadataChanged;

            // Stop all fetch loops
            var loops = _fetchLoops.Values.ToList();
            _fetchLoops.Clear();

            foreach (var loop in loops)
            {
                loop.Cts.Cancel();
                try { await loop.Task.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                loop.Cts.Dispose();
            }
        }

        // ── Partition Management ─────────────────────────────────────────

        public void StartFetchPartition(string topic, int partition, string leaderNodeId)
        {
            var key = PartKey(topic, partition);
            if (_fetchLoops.ContainsKey(key)) return;

            var cts = new CancellationTokenSource();
            var task = RunFetchLoopAsync(topic, partition, leaderNodeId, cts.Token);
            _fetchLoops[key] = new FetchLoop(task, cts, leaderNodeId, topic, partition);
        }

        public void StopFetchPartition(string topic, int partition)
        {
            var key = PartKey(topic, partition);
            if (_fetchLoops.TryRemove(key, out var loop))
            {
                loop.Cts.Cancel();
                loop.Cts.Dispose();
            }
        }

        // ── Status ───────────────────────────────────────────────────────

        public ReplicaFetchStatus GetFetchStatus(string topic, int partition)
        {
            var key = PartKey(topic, partition);
            _fetchLoops.TryGetValue(key, out var loop);
            return new ReplicaFetchStatus
            {
                Topic = topic,
                Partition = partition,
                LeaderNodeId = loop?.LeaderNodeId,
                LocalOffset = loop?.LocalOffset ?? -1,
                LeaderHighWatermark = loop?.LeaderHighWatermark ?? -1,
                Active = loop != null && !loop.Cts.IsCancellationRequested,
                LastFetchTime = loop?.LastFetchTime ?? default
            };
        }

        public IReadOnlyList<ReplicaFetchStatus> GetAllFetchStatuses()
            => _fetchLoops.Values.Select(l => new ReplicaFetchStatus
            {
                Topic = l.Topic,
                Partition = l.Partition,
                LeaderNodeId = l.LeaderNodeId,
                LocalOffset = l.LocalOffset,
                LeaderHighWatermark = l.LeaderHighWatermark,
                Active = !l.Cts.IsCancellationRequested,
                LastFetchTime = l.LastFetchTime
            }).ToList();

        // ── Fetch Loop ───────────────────────────────────────────────────

        private async Task RunFetchLoopAsync(
            string topic, int partition, string leaderNodeId, CancellationToken ct)
        {
            long localOffset = -1;
            var backoff = InitialBackoff;

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var messages = await _leaderReader(leaderNodeId, topic, partition,
                        localOffset + 1, FetchBatchSize, ct).ConfigureAwait(false);

                    if (messages != null && messages.Count > 0)
                    {
                        var highestWritten = await _localWriter(topic, partition, messages, ct)
                            .ConfigureAwait(false);
                        localOffset = highestWritten;

                        // Update loop status
                        var key = PartKey(topic, partition);
                        if (_fetchLoops.TryGetValue(key, out var loop))
                        {
                            loop.LocalOffset = localOffset;
                            loop.LastFetchTime = DateTime.UtcNow;
                        }

                        backoff = InitialBackoff; // Reset backoff on success
                    }
                    else
                    {
                        // No new data — wait fetch interval before next poll
                        await Task.Delay(FetchInterval, ct).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch
                {
                    // Exponential backoff on failure
                    await Task.Delay(backoff, ct).ConfigureAwait(false);
                    backoff = TimeSpan.FromMilliseconds(Math.Min(backoff.TotalMilliseconds * 2, MaxBackoff.TotalMilliseconds));
                }
            }
        }

        // ── Metadata Change Handler ──────────────────────────────────────

        private void OnMetadataChanged(object sender, MetadataChangedEventArgs e)
        {
            if (!_running) return;

            // Reconcile fetch loops with current assignments
            var myFollowerAssignments = _metadata.GetNodeAssignments(LocalNodeId)
                .Where(a => a.LeaderNodeId != LocalNodeId &&
                            a.ReplicaNodeIds != null &&
                            a.ReplicaNodeIds.Contains(LocalNodeId))
                .ToList();

            var desiredKeys = new HashSet<string>(myFollowerAssignments.Select(a => PartKey(a.Topic, a.Partition)));

            // Stop loops no longer needed
            foreach (var key in _fetchLoops.Keys.ToList())
            {
                if (!desiredKeys.Contains(key))
                    StopFetchPartitionByKey(key);
            }

            // Start new loops
            foreach (var a in myFollowerAssignments)
            {
                var key = PartKey(a.Topic, a.Partition);
                if (!_fetchLoops.ContainsKey(key))
                    StartFetchPartition(a.Topic, a.Partition, a.LeaderNodeId);
                else if (_fetchLoops.TryGetValue(key, out var loop) && loop.LeaderNodeId != a.LeaderNodeId)
                {
                    // Leader changed — restart fetch
                    StopFetchPartitionByKey(key);
                    StartFetchPartition(a.Topic, a.Partition, a.LeaderNodeId);
                }
            }
        }

        private void StopFetchPartitionByKey(string key)
        {
            if (_fetchLoops.TryRemove(key, out var loop))
            {
                loop.Cts.Cancel();
                loop.Cts.Dispose();
            }
        }

        // ── Internal ─────────────────────────────────────────────────────

        private static string PartKey(string topic, int partition) => $"{topic}|{partition}";

        private sealed class FetchLoop
        {
            public Task Task { get; }
            public CancellationTokenSource Cts { get; }
            public string LeaderNodeId { get; }
            public string Topic { get; }
            public int Partition { get; }
            public long LocalOffset { get; set; } = -1;
            public long LeaderHighWatermark { get; set; } = -1;
            public DateTime LastFetchTime { get; set; }

            public FetchLoop(Task task, CancellationTokenSource cts, string leaderNodeId, string topic, int partition)
            {
                Task = task;
                Cts = cts;
                LeaderNodeId = leaderNodeId;
                Topic = topic;
                Partition = partition;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await StopAsync().ConfigureAwait(false);
        }
    }
}
