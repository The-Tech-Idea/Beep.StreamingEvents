using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// In-memory implementation of <see cref="IStreamStorageProvider"/> for
    /// development, testing, and scenarios where persistence across restarts is not needed.
    /// <para>
    /// Thread-safe. All data lives in dictionaries — no files, no database.
    /// Swap this for <c>SQLiteStorageProvider</c> or <c>LiteDBStorageProvider</c>
    /// to get persistence without changing any engine code.
    /// </para>
    /// </summary>
    public sealed class InMemoryStorageProvider : IStreamStorageProvider
    {
        public string ProviderName => "InMemory";
        public bool SupportsPersistence => false;

        // ── Internal storage ──────────────────────────────────────────────────

        // topic → TopicStore
        private readonly ConcurrentDictionary<string, TopicStore> _topics = new();

        // (consumerGroup, topic, partition) → committed offset
        private readonly ConcurrentDictionary<(string Group, string Topic, int Partition), long> _offsets = new();

        // ── Lifecycle ─────────────────────────────────────────────────────────

        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _topics.Clear();
            _offsets.Clear();
            return ValueTask.CompletedTask;
        }

        // ── Topic management ──────────────────────────────────────────────────

        public Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(topic))
                throw new ArgumentException("Topic name cannot be empty.", nameof(topic));
            if (partitionCount < 1)
                throw new ArgumentOutOfRangeException(nameof(partitionCount), "Must be at least 1.");

            _topics.GetOrAdd(topic, _ => new TopicStore(topic, partitionCount, config ?? TopicStorageConfig.Default));
            return Task.CompletedTask;
        }

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            _topics.TryRemove(topic, out _);

            // Clean up offsets for this topic
            var keysToRemove = _offsets.Keys.Where(k => k.Topic == topic).ToList();
            foreach (var key in keysToRemove)
                _offsets.TryRemove(key, out _);

            return Task.CompletedTask;
        }

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_topics.ContainsKey(topic));
        }

        public Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<string>>(_topics.Keys.ToList());
        }

        public Task<StoredTopicMetadata> GetTopicMetadataAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(topic, out var store))
                return Task.FromResult<StoredTopicMetadata>(null);

            var hwms = new Dictionary<int, long>();
            for (int i = 0; i < store.PartitionCount; i++)
            {
                hwms[i] = store.GetLatestOffset(i);
            }

            return Task.FromResult(new StoredTopicMetadata
            {
                TopicName = topic,
                PartitionCount = store.PartitionCount,
                Config = store.Config,
                CreatedAt = store.CreatedAt,
                PartitionHighWatermarks = hwms
            });
        }

        // ── Message storage ───────────────────────────────────────────────────

        public Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken cancellationToken = default)
        {
            var store = GetStore(topic);
            long offset = store.Append(partition, message);
            return Task.FromResult(offset);
        }

        public Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken = default)
        {
            var store = GetStore(topic);
            long lastOffset = -1;
            foreach (var msg in messages)
            {
                lastOffset = store.Append(partition, msg);
            }
            return Task.FromResult(lastOffset);
        }

        public Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken cancellationToken = default)
        {
            var store = GetStore(topic);
            var messages = store.Read(partition, fromOffset, maxCount);
            return Task.FromResult(messages);
        }

        public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            var store = GetStore(topic);
            return Task.FromResult(store.GetLatestOffset(partition));
        }

        public Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            var store = GetStore(topic);
            return Task.FromResult(store.GetEarliestOffset(partition));
        }

        // ── Consumer group offsets ────────────────────────────────────────────

        public Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default)
        {
            _offsets[(consumerGroup, topic, partition)] = offset;
            return Task.CompletedTask;
        }

        public Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_offsets.TryGetValue((consumerGroup, topic, partition), out var offset) ? offset : -1L);
        }

        public Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            var infos = _offsets
                .Where(kvp => string.IsNullOrWhiteSpace(consumerGroup)
                    || kvp.Key.Group == consumerGroup)
                .Select(kvp => new ConsumerGroupOffsetInfo
                {
                    ConsumerGroup = kvp.Key.Group,
                    Topic = kvp.Key.Topic,
                    Partition = kvp.Key.Partition,
                    CommittedOffset = kvp.Value
                })
                .ToList();

            return Task.FromResult<IReadOnlyList<ConsumerGroupOffsetInfo>>(infos);
        }

        // ── Retention ─────────────────────────────────────────────────────────

        public Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(topic, out var store)) return Task.CompletedTask;
            if (!store.Config.HasRetentionPolicy && !store.Config.IsCompacted) return Task.CompletedTask;

            for (int p = 0; p < store.PartitionCount; p++)
            {
                if (store.Config.RetentionPeriod.HasValue)
                {
                    var cutoff = DateTime.UtcNow - store.Config.RetentionPeriod.Value;
                    store.PurgeOlderThan(p, cutoff);
                }

                if (store.Config.MaxMessageCount.HasValue)
                {
                    store.PurgeByCount(p, store.Config.MaxMessageCount.Value);
                }

                if (store.Config.IsCompacted)
                {
                    store.Compact(p);
                }
            }

            // Size-based retention is aggregate across all partitions
            if (store.Config.MaxSizeBytes.HasValue)
            {
                store.PurgeBySizeBytes(store.Config.MaxSizeBytes.Value);
            }

            return Task.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private TopicStore GetStore(string topic)
        {
            if (_topics.TryGetValue(topic, out var store)) return store;
            throw new InvalidOperationException($"Topic '{topic}' does not exist.");
        }

        // ══════════════════════════════════════════════════════════════════════
        // Internal topic store — one per topic
        // ══════════════════════════════════════════════════════════════════════

        private sealed class TopicStore
        {
            public string TopicName { get; }
            public int PartitionCount { get; }
            public TopicStorageConfig Config { get; }
            public DateTime CreatedAt { get; } = DateTime.UtcNow;

            // partition → sorted list of messages
            private readonly ConcurrentDictionary<int, PartitionLog> _partitions = new();

            public TopicStore(string name, int partitions, TopicStorageConfig config)
            {
                TopicName = name;
                PartitionCount = partitions;
                Config = config;
                for (int i = 0; i < partitions; i++)
                    _partitions[i] = new PartitionLog();
            }

            public long Append(int partition, StoredMessage message)
            {
                var log = GetPartition(partition);
                return log.Append(message);
            }

            public IReadOnlyList<StoredMessage> Read(int partition, long fromOffset, int maxCount)
            {
                var log = GetPartition(partition);
                return log.Read(fromOffset, maxCount);
            }

            public long GetLatestOffset(int partition)
            {
                var log = GetPartition(partition);
                return log.LatestOffset;
            }

            public long GetEarliestOffset(int partition)
            {
                var log = GetPartition(partition);
                return log.EarliestOffset;
            }

            public void PurgeOlderThan(int partition, DateTime cutoff)
            {
                var log = GetPartition(partition);
                log.PurgeOlderThan(cutoff);
            }

            public void Compact(int partition)
            {
                var log = GetPartition(partition);
                log.Compact();
            }

            public void PurgeByCount(int partition, long maxCount)
            {
                var log = GetPartition(partition);
                log.PurgeByCount(maxCount);
            }

            public void PurgeBySizeBytes(long maxSizeBytes)
            {
                // Calculate total size across all partitions, purge oldest messages globally
                long totalSize = 0;
                for (int p = 0; p < PartitionCount; p++)
                    totalSize += GetPartition(p).EstimatedSizeBytes;

                if (totalSize <= maxSizeBytes) return;

                // Remove oldest messages across partitions until under limit
                while (totalSize > maxSizeBytes)
                {
                    // Find partition with the oldest message
                    int oldestPartition = -1;
                    DateTime oldestTime = DateTime.MaxValue;

                    for (int p = 0; p < PartitionCount; p++)
                    {
                        var log = GetPartition(p);
                        var oldest = log.OldestTimestamp;
                        if (oldest.HasValue && oldest.Value < oldestTime)
                        {
                            oldestTime = oldest.Value;
                            oldestPartition = p;
                        }
                    }

                    if (oldestPartition < 0) break;

                    long freed = GetPartition(oldestPartition).PurgeOldest();
                    if (freed == 0) break;
                    totalSize -= freed;
                }
            }

            private PartitionLog GetPartition(int partition)
            {
                if (partition < 0 || partition >= PartitionCount)
                    throw new ArgumentOutOfRangeException(nameof(partition), $"Partition {partition} out of range [0..{PartitionCount - 1}].");
                return _partitions[partition];
            }
        }

        // ══════════════════════════════════════════════════════════════════════
        // Partition log — ordered append-only log with offset assignment
        // ══════════════════════════════════════════════════════════════════════

        private sealed class PartitionLog
        {
            private readonly List<StoredMessage> _messages = new();
            private readonly object _lock = new();
            private long _nextOffset;

            public long LatestOffset
            {
                get { lock (_lock) return _nextOffset - 1; }
            }

            public long EarliestOffset
            {
                get { lock (_lock) return _messages.Count > 0 ? _messages[0].Offset : -1; }
            }

            public long Append(StoredMessage message)
            {
                lock (_lock)
                {
                    message.Offset = _nextOffset++;
                    _messages.Add(message);
                    return message.Offset;
                }
            }

            public IReadOnlyList<StoredMessage> Read(long fromOffset, int maxCount)
            {
                lock (_lock)
                {
                    if (_messages.Count == 0) return Array.Empty<StoredMessage>();

                    // Binary search for the starting position
                    int startIndex = FindIndex(fromOffset);
                    if (startIndex < 0 || startIndex >= _messages.Count)
                        return Array.Empty<StoredMessage>();

                    int count = Math.Min(maxCount, _messages.Count - startIndex);
                    return _messages.GetRange(startIndex, count).ToList();
                }
            }

            public void PurgeOlderThan(DateTime cutoff)
            {
                lock (_lock)
                {
                    _messages.RemoveAll(m => m.Timestamp < cutoff);
                }
            }

            public void Compact()
            {
                lock (_lock)
                {
                    // Keep only the latest message per key
                    var compacted = _messages
                        .Where(m => m.Key != null)
                        .GroupBy(m => m.Key)
                        .Select(g => g.Last())
                        .Concat(_messages.Where(m => m.Key == null)) // Keep null-key messages as-is
                        .OrderBy(m => m.Offset)
                        .ToList();

                    _messages.Clear();
                    _messages.AddRange(compacted);
                }
            }

            public void PurgeByCount(long maxCount)
            {
                lock (_lock)
                {
                    if (_messages.Count <= maxCount) return;
                    int removeCount = _messages.Count - (int)Math.Min(maxCount, int.MaxValue);
                    _messages.RemoveRange(0, removeCount);
                }
            }

            /// <summary>Removes the single oldest message. Returns estimated bytes freed.</summary>
            public long PurgeOldest()
            {
                lock (_lock)
                {
                    if (_messages.Count == 0) return 0;
                    long size = EstimateMessageSize(_messages[0]);
                    _messages.RemoveAt(0);
                    return size;
                }
            }

            public long EstimatedSizeBytes
            {
                get
                {
                    lock (_lock)
                    {
                        return _messages.Sum(m => EstimateMessageSize(m));
                    }
                }
            }

            public DateTime? OldestTimestamp
            {
                get
                {
                    lock (_lock)
                    {
                        return _messages.Count > 0 ? _messages[0].Timestamp : null;
                    }
                }
            }

            private static long EstimateMessageSize(StoredMessage m) =>
                (m.Value?.Length ?? 0) + (m.Key?.Length ?? 0) * 2 + 64; // payload + key + overhead

            private int FindIndex(long offset)
            {
                if (_messages.Count == 0) return -1;
                if (offset <= _messages[0].Offset) return 0;
                if (offset > _messages[_messages.Count - 1].Offset) return -1;

                // Binary search
                int lo = 0, hi = _messages.Count - 1;
                while (lo <= hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (_messages[mid].Offset == offset) return mid;
                    if (_messages[mid].Offset < offset) lo = mid + 1;
                    else hi = mid - 1;
                }
                return lo < _messages.Count ? lo : -1;
            }
        }
    }
}
