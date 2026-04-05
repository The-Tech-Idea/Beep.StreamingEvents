using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Characters invalid in file/directory names on any platform (Windows, macOS, Linux).
    /// Using a fixed set ensures consistent sanitization regardless of the current OS,
    /// so data directories are portable across platforms.
    /// </summary>
    internal static class CrossPlatformPath
    {
        internal static readonly char[] InvalidNameChars =
            Path.GetInvalidFileNameChars()
                .Union(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' })
                .ToArray();

        internal static string SanitizeName(string name) =>
            string.Join("_", name.Split(InvalidNameChars));
    }

    /// <summary>
    /// Kafka-style file-based <see cref="IStreamStorageProvider"/> that persists messages
    /// to append-only log segments with sparse offset indexes.
    /// <para>
    /// Layout:
    /// <code>
    /// {dataDir}/
    ///   {topic}/
    ///     partition-{N}/
    ///       segment-{baseOffset}.log   — append-only binary log
    ///       segment-{baseOffset}.idx   — sparse offset → file-position index
    ///     __consumer_offsets/
    ///       {consumerGroup}.json
    ///     topic-meta.json
    /// </code>
    /// </para>
    /// </summary>
    public sealed class FileBasedStorageProvider : IStreamStorageProvider, IHotSegmentCatalog
    {
        public string ProviderName => "File";
        public bool SupportsPersistence => true;

        private readonly string _dataDir;
        private readonly long _maxSegmentBytes;
        private readonly int _indexIntervalBytes;

        // topic → TopicState
        private readonly ConcurrentDictionary<string, TopicState> _topics = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Creates a new file-based storage provider.
        /// </summary>
        /// <param name="dataDir">Root directory for all topic data.</param>
        /// <param name="maxSegmentBytes">Maximum segment file size before rollover (default: 1 GB).</param>
        /// <param name="indexIntervalBytes">Byte interval between index entries (default: 4096).</param>
        public FileBasedStorageProvider(string dataDir, long maxSegmentBytes = 1_073_741_824, int indexIntervalBytes = 4096)
        {
            _dataDir = dataDir ?? throw new ArgumentNullException(nameof(dataDir));
            _maxSegmentBytes = maxSegmentBytes;
            _indexIntervalBytes = indexIntervalBytes;
        }

        /// <summary>
        /// Creates a provider from a <see cref="BeepStreamConfigFile"/>.
        /// </summary>
        public FileBasedStorageProvider(BeepStreamConfigFile config)
        {
            _dataDir = config.GetString("storage.file.data.dir", "./data");
            _maxSegmentBytes = config.GetLong("storage.file.segment.max.bytes", 1_073_741_824);
            _indexIntervalBytes = config.GetInt("storage.file.index.interval", 4096);
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────

        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(_dataDir);

            // Discover existing topics from disk
            foreach (var dir in Directory.EnumerateDirectories(_dataDir))
            {
                var metaPath = Path.Combine(dir, "topic-meta.json");
                if (!File.Exists(metaPath)) continue;

                var meta = JsonSerializer.Deserialize<TopicMeta>(File.ReadAllText(metaPath));
                if (meta == null) continue;

                var state = new TopicState(dir, meta.TopicName, meta.PartitionCount, meta.Config, meta.CreatedAt, _maxSegmentBytes, _indexIntervalBytes);
                state.RecoverPartitions();
                _topics[meta.TopicName] = state;
            }

            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var kvp in _topics)
                kvp.Value.Dispose();
            _topics.Clear();
            await Task.CompletedTask;
        }

        // ── Topic management ──────────────────────────────────────────────────

        public Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(topic))
                throw new ArgumentException("Topic name cannot be empty.", nameof(topic));
            if (partitionCount < 1)
                throw new ArgumentOutOfRangeException(nameof(partitionCount), "Must be at least 1.");

            config ??= TopicStorageConfig.Default;
            var topicDir = Path.Combine(_dataDir, SanitizeName(topic));
            Directory.CreateDirectory(topicDir);

            var state = new TopicState(topicDir, topic, partitionCount, config, DateTime.UtcNow, _maxSegmentBytes, _indexIntervalBytes);
            state.InitializePartitions();

            // Write metadata
            var meta = new TopicMeta { TopicName = topic, PartitionCount = partitionCount, Config = config, CreatedAt = state.CreatedAt };
            File.WriteAllText(Path.Combine(topicDir, "topic-meta.json"), JsonSerializer.Serialize(meta));

            _topics[topic] = state;
            return Task.CompletedTask;
        }

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (_topics.TryRemove(topic, out var state))
            {
                state.Dispose();
                var dir = Path.Combine(_dataDir, SanitizeName(topic));
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            return Task.CompletedTask;
        }

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
            => Task.FromResult(_topics.ContainsKey(topic));

        public Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(_topics.Keys.ToList());

        public Task<StoredTopicMetadata> GetTopicMetadataAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(topic, out var state))
                return Task.FromResult<StoredTopicMetadata>(null);

            var hwms = new Dictionary<int, long>();
            for (int i = 0; i < state.PartitionCount; i++)
                hwms[i] = state.GetPartition(i).LatestOffset;

            return Task.FromResult(new StoredTopicMetadata
            {
                TopicName = topic,
                PartitionCount = state.PartitionCount,
                Config = state.Config,
                CreatedAt = state.CreatedAt,
                PartitionHighWatermarks = hwms
            });
        }

        // ── Message storage ───────────────────────────────────────────────────

        public Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            var log = state.GetPartition(partition);
            long offset = log.Append(message);
            return Task.FromResult(offset);
        }

        public Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            var log = state.GetPartition(partition);
            long lastOffset = -1;
            foreach (var msg in messages)
                lastOffset = log.Append(msg);
            return Task.FromResult(lastOffset);
        }

        public Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            var log = state.GetPartition(partition);
            return Task.FromResult(log.Read(fromOffset, maxCount));
        }

        public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            return Task.FromResult(state.GetPartition(partition).LatestOffset);
        }

        public Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            return Task.FromResult(state.GetPartition(partition).EarliestOffset);
        }

        // ── Consumer group offsets ────────────────────────────────────────────

        public Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            state.CommitOffset(consumerGroup, partition, offset);
            return Task.CompletedTask;
        }

        public Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            return Task.FromResult(state.GetCommittedOffset(consumerGroup, partition));
        }

        public Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            var result = new List<ConsumerGroupOffsetInfo>();
            foreach (var kvp in _topics)
            {
                var offsets = kvp.Value.GetAllOffsetsForGroup(consumerGroup);
                foreach (var (part, off) in offsets)
                {
                    result.Add(new ConsumerGroupOffsetInfo
                    {
                        ConsumerGroup = consumerGroup,
                        Topic = kvp.Key,
                        Partition = part,
                        CommittedOffset = off
                    });
                }
            }
            return Task.FromResult<IReadOnlyList<ConsumerGroupOffsetInfo>>(result);
        }

        public Task<IReadOnlyList<HotSegmentDescriptor>> ListSegmentsAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            return Task.FromResult<IReadOnlyList<HotSegmentDescriptor>>(
                state.GetPartition(partition).GetClosedSegments(topic, partition));
        }

        // ── Retention ─────────────────────────────────────────────────────────

        public Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(topic, out var state)) return Task.CompletedTask;
            if (!state.Config.HasRetentionPolicy && !state.Config.IsCompacted) return Task.CompletedTask;

            for (int p = 0; p < state.PartitionCount; p++)
            {
                if (state.Config.RetentionPeriod.HasValue)
                {
                    var cutoff = DateTime.UtcNow - state.Config.RetentionPeriod.Value;
                    state.GetPartition(p).PurgeOlderThan(cutoff);
                }

                if (state.Config.MaxMessageCount.HasValue)
                {
                    state.GetPartition(p).PurgeByCount(state.Config.MaxMessageCount.Value);
                }

                if (state.Config.IsCompacted)
                    state.GetPartition(p).Compact();
            }

            // Size-based: aggregate across all partitions
            if (state.Config.MaxSizeBytes.HasValue)
            {
                long total = 0;
                for (int p = 0; p < state.PartitionCount; p++)
                    total += state.GetPartition(p).TotalSizeBytes;

                if (total > state.Config.MaxSizeBytes.Value)
                {
                    // Remove oldest closed segments across partitions until under limit
                    for (int p = 0; p < state.PartitionCount && total > state.Config.MaxSizeBytes.Value; p++)
                    {
                        long freed = state.GetPartition(p).PurgeOldestSegment();
                        total -= freed;
                    }
                }
            }

            return Task.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private TopicState GetState(string topic)
        {
            if (_topics.TryGetValue(topic, out var state)) return state;
            throw new InvalidOperationException($"Topic '{topic}' does not exist.");
        }

        private static string SanitizeName(string name) =>
            CrossPlatformPath.SanitizeName(name);

        // ══════════════════════════════════════════════════════════════════════
        // Metadata persisted to topic-meta.json
        // ══════════════════════════════════════════════════════════════════════

        private sealed class TopicMeta
        {
            public string TopicName { get; set; }
            public int PartitionCount { get; set; }
            public TopicStorageConfig Config { get; set; }
            public DateTime CreatedAt { get; set; }
        }

        // ══════════════════════════════════════════════════════════════════════
        // TopicState — per-topic state with partition logs and offsets
        // ══════════════════════════════════════════════════════════════════════

        private sealed class TopicState : IDisposable
        {
            public string TopicName { get; }
            public int PartitionCount { get; }
            public TopicStorageConfig Config { get; }
            public DateTime CreatedAt { get; }

            private readonly string _topicDir;
            private readonly FilePartitionLog[] _partitions;
            private readonly string _offsetsDir;
            private readonly long _maxSegmentBytes;
            private readonly int _indexIntervalBytes;

            public TopicState(string topicDir, string topicName, int partitionCount, TopicStorageConfig config,
                DateTime createdAt, long maxSegmentBytes, int indexIntervalBytes)
            {
                _topicDir = topicDir;
                TopicName = topicName;
                PartitionCount = partitionCount;
                Config = config;
                CreatedAt = createdAt;
                _maxSegmentBytes = maxSegmentBytes;
                _indexIntervalBytes = indexIntervalBytes;
                _partitions = new FilePartitionLog[partitionCount];
                _offsetsDir = Path.Combine(topicDir, "__consumer_offsets");
            }

            public void InitializePartitions()
            {
                Directory.CreateDirectory(_offsetsDir);
                for (int i = 0; i < PartitionCount; i++)
                {
                    var partDir = Path.Combine(_topicDir, $"partition-{i}");
                    Directory.CreateDirectory(partDir);
                    _partitions[i] = new FilePartitionLog(partDir, _maxSegmentBytes, _indexIntervalBytes);
                }
            }

            public void RecoverPartitions()
            {
                Directory.CreateDirectory(_offsetsDir);
                for (int i = 0; i < PartitionCount; i++)
                {
                    var partDir = Path.Combine(_topicDir, $"partition-{i}");
                    Directory.CreateDirectory(partDir);
                    _partitions[i] = new FilePartitionLog(partDir, _maxSegmentBytes, _indexIntervalBytes);
                    _partitions[i].Recover();
                }
            }

            public FilePartitionLog GetPartition(int partition)
            {
                if (partition < 0 || partition >= PartitionCount)
                    throw new ArgumentOutOfRangeException(nameof(partition), $"Partition {partition} out of range [0..{PartitionCount - 1}].");
                return _partitions[partition];
            }

            public void CommitOffset(string consumerGroup, int partition, long offset)
            {
                var path = Path.Combine(_offsetsDir, $"{SanitizeName(consumerGroup)}.json");
                Dictionary<string, long> offsets;

                lock (_offsetsDir) // serialize offset file writes for this topic
                {
                    if (File.Exists(path))
                    {
                        offsets = JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(path))
                                  ?? new Dictionary<string, long>();
                    }
                    else
                    {
                        offsets = new Dictionary<string, long>();
                    }

                    offsets[$"{partition}"] = offset;
                    File.WriteAllText(path, JsonSerializer.Serialize(offsets));
                }
            }

            public long GetCommittedOffset(string consumerGroup, int partition)
            {
                var path = Path.Combine(_offsetsDir, $"{SanitizeName(consumerGroup)}.json");
                if (!File.Exists(path)) return -1L;

                var offsets = JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(path));
                return offsets != null && offsets.TryGetValue($"{partition}", out var o) ? o : -1L;
            }

            public IReadOnlyList<(int Partition, long Offset)> GetAllOffsetsForGroup(string consumerGroup)
            {
                var path = Path.Combine(_offsetsDir, $"{SanitizeName(consumerGroup)}.json");
                if (!File.Exists(path)) return Array.Empty<(int, long)>();

                var offsets = JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(path));
                if (offsets == null) return Array.Empty<(int, long)>();

                return offsets.Select(kvp => (int.Parse(kvp.Key), kvp.Value)).ToList();
            }

            private static string SanitizeName(string name) =>
                CrossPlatformPath.SanitizeName(name);

            public void Dispose()
            {
                foreach (var p in _partitions)
                    p?.Dispose();
            }
        }

        // ══════════════════════════════════════════════════════════════════════
        // FilePartitionLog — append-only binary log with sparse offset index
        // ══════════════════════════════════════════════════════════════════════
        //
        // Binary record format (variable length):
        //   [4 bytes] total record length (excluding this header)
        //   [8 bytes] offset (long, big-endian)
        //   [8 bytes] timestamp ticks (long, big-endian)
        //   [4 bytes] key length  (0 for null)
        //   [N bytes] key UTF-8
        //   [4 bytes] value length
        //   [N bytes] value
        //   [4 bytes] headers JSON length (0 for null/empty)
        //   [N bytes] headers JSON UTF-8
        //   [4 bytes] eventType length (0 for null)
        //   [N bytes] eventType UTF-8
        //   [4 bytes] eventId length (0 for null)
        //   [N bytes] eventId UTF-8
        //   [4 bytes] CRC32 of all preceding bytes in the record
        //
        // Index format (fixed 16 bytes per entry):
        //   [8 bytes] offset (long, big-endian)
        //   [8 bytes] file position (long, big-endian)
        //
        // ══════════════════════════════════════════════════════════════════════

        private sealed class FilePartitionLog : IDisposable
        {
            private readonly string _partDir;
            private readonly long _maxSegmentBytes;
            private readonly int _indexIntervalBytes;
            private readonly object _lock = new();

            private long _nextOffset;
            private long _earliestOffset = -1;

            // Active segment
            private FileStream _activeLog;
            private FileStream _activeIdx;
            private long _activeBaseOffset;
            private long _bytesSinceLastIndex;

            // All segments (base offset → segment info) in sorted order
            private readonly SortedList<long, SegmentInfo> _segments = new();

            public long LatestOffset
            {
                get { lock (_lock) return _nextOffset - 1; }
            }

            public long EarliestOffset
            {
                get { lock (_lock) return _earliestOffset; }
            }

            public FilePartitionLog(string partDir, long maxSegmentBytes, int indexIntervalBytes)
            {
                _partDir = partDir;
                _maxSegmentBytes = maxSegmentBytes;
                _indexIntervalBytes = indexIntervalBytes;
            }

            /// <summary>Initialize fresh (no existing segments).</summary>
            public void Recover()
            {
                lock (_lock)
                {
                    // Discover existing segment files
                    foreach (var logFile in Directory.EnumerateFiles(_partDir, "segment-*.log"))
                    {
                        var baseName = Path.GetFileNameWithoutExtension(logFile);
                        if (!long.TryParse(baseName.Replace("segment-", ""), out long baseOffset)) continue;

                        var idxFile = Path.Combine(_partDir, $"segment-{baseOffset}.idx");
                        _segments[baseOffset] = new SegmentInfo { BaseOffset = baseOffset, LogPath = logFile, IdxPath = idxFile };
                    }

                    if (_segments.Count == 0)
                    {
                        // No data yet — create initial segment
                        OpenNewSegment(0);
                        return;
                    }

                    // Replay to find _nextOffset and _earliestOffset
                    _earliestOffset = _segments.Keys[0];
                    var lastSeg = _segments.Values[_segments.Count - 1];

                    // Scan last segment to find highest offset
                    long highestOffset = lastSeg.BaseOffset - 1;
                    using (var reader = new FileStream(lastSeg.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        while (reader.Position < reader.Length)
                        {
                            var msg = TryReadRecord(reader);
                            if (msg == null) break;
                            highestOffset = msg.Offset;
                        }
                    }

                    _nextOffset = highestOffset + 1;

                    // Open the last segment for appending.
                    // FileShare.ReadWrite allows other nodes in the same demo cluster to open the
                    // same segment files concurrently (cross-process shared-file pub/sub pattern).
                    _activeBaseOffset = lastSeg.BaseOffset;
                    _activeLog = new FileStream(lastSeg.LogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    _activeIdx = new FileStream(lastSeg.IdxPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
                    _activeIdx.Seek(0, SeekOrigin.End);
                    _bytesSinceLastIndex = 0;
                }
            }

            public long Append(StoredMessage message)
            {
                lock (_lock)
                {
                    if (_activeLog == null)
                        OpenNewSegment(_nextOffset);

                    message.Offset = _nextOffset;
                    long filePos = _activeLog.Position;

                    var recordBytes = SerializeRecord(message);
                    _activeLog.Write(recordBytes, 0, recordBytes.Length);
                    _activeLog.Flush();

                    // Write index entry if enough bytes have been written since last one
                    _bytesSinceLastIndex += recordBytes.Length;
                    if (_bytesSinceLastIndex >= _indexIntervalBytes)
                    {
                        WriteIndexEntry(_nextOffset, filePos);
                        _bytesSinceLastIndex = 0;
                    }

                    if (_earliestOffset < 0) _earliestOffset = _nextOffset;

                    long assigned = _nextOffset++;

                    // Roll segment if too large
                    if (_activeLog.Length >= _maxSegmentBytes)
                        RollSegment();

                    return assigned;
                }
            }

            public IReadOnlyList<StoredMessage> Read(long fromOffset, int maxCount)
            {
                lock (_lock)
                {
                    if (_nextOffset == 0 || fromOffset > _nextOffset - 1)
                        return Array.Empty<StoredMessage>();

                    var results = new List<StoredMessage>(maxCount);

                    // Find the segment containing fromOffset
                    long segBase = FindSegmentBase(fromOffset);
                    if (segBase < 0) return Array.Empty<StoredMessage>();

                    // Iterate through segments starting from segBase
                    int segIdx = _segments.IndexOfKey(segBase);
                    for (int s = segIdx; s < _segments.Count && results.Count < maxCount; s++)
                    {
                        var seg = _segments.Values[s];
                        long seekPos = LookupIndexPosition(seg, fromOffset);

                        using var reader = new FileStream(seg.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        reader.Seek(seekPos, SeekOrigin.Begin);

                        while (reader.Position < reader.Length && results.Count < maxCount)
                        {
                            var msg = TryReadRecord(reader);
                            if (msg == null) break;
                            if (msg.Offset >= fromOffset)
                                results.Add(msg);
                        }

                        // For subsequent segments, read from beginning
                        fromOffset = long.MinValue;
                    }

                    return results;
                }
            }

            public void PurgeOlderThan(DateTime cutoff)
            {
                lock (_lock)
                {
                    // Remove entire segments where all messages are older than cutoff
                    var toRemove = new List<long>();
                    foreach (var kvp in _segments)
                    {
                        if (kvp.Key == _activeBaseOffset) continue; // don't delete active segment

                        // Check the last message in the segment
                        var lastMsg = ReadLastMessageInSegment(kvp.Value);
                        if (lastMsg != null && lastMsg.Timestamp < cutoff)
                            toRemove.Add(kvp.Key);
                    }

                    foreach (var baseOff in toRemove)
                    {
                        if (_segments.TryGetValue(baseOff, out var seg))
                        {
                            _segments.Remove(baseOff);
                            TryDeleteFile(seg.LogPath);
                            TryDeleteFile(seg.IdxPath);
                        }
                    }

                    // Update earliest offset
                    if (_segments.Count > 0)
                    {
                        var firstSeg = _segments.Values[0];
                        using var reader = new FileStream(firstSeg.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        var first = TryReadRecord(reader);
                        _earliestOffset = first?.Offset ?? -1;
                    }
                    else
                    {
                        _earliestOffset = -1;
                    }
                }
            }

            public void Compact()
            {
                // Compaction for file-based storage: rebuild segments keeping only latest per key.
                // This is a simplified version — production would be incremental.
                lock (_lock)
                {
                    var allMessages = new List<StoredMessage>();
                    foreach (var seg in _segments.Values)
                    {
                        using var reader = new FileStream(seg.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        while (reader.Position < reader.Length)
                        {
                            var msg = TryReadRecord(reader);
                            if (msg == null) break;
                            allMessages.Add(msg);
                        }
                    }

                    // Keep latest per key
                    var compacted = allMessages
                        .Where(m => m.Key != null)
                        .GroupBy(m => m.Key)
                        .Select(g => g.Last())
                        .Concat(allMessages.Where(m => m.Key == null))
                        .OrderBy(m => m.Offset)
                        .ToList();

                    // Close active segment
                    CloseActiveSegment();

                    // Delete all segments
                    foreach (var seg in _segments.Values)
                    {
                        TryDeleteFile(seg.LogPath);
                        TryDeleteFile(seg.IdxPath);
                    }
                    _segments.Clear();

                    // Rewrite
                    _nextOffset = 0;
                    _earliestOffset = -1;
                    OpenNewSegment(0);

                    foreach (var msg in compacted)
                    {
                        msg.Offset = _nextOffset++;
                        if (_earliestOffset < 0) _earliestOffset = msg.Offset;

                        long filePos = _activeLog.Position;
                        var bytes = SerializeRecord(msg);
                        _activeLog.Write(bytes, 0, bytes.Length);

                        _bytesSinceLastIndex += bytes.Length;
                        if (_bytesSinceLastIndex >= _indexIntervalBytes)
                        {
                            WriteIndexEntry(msg.Offset, filePos);
                            _bytesSinceLastIndex = 0;
                        }

                        if (_activeLog.Length >= _maxSegmentBytes)
                            RollSegment();
                    }

                    _activeLog?.Flush();
                }
            }

            // ── Count / size retention ─────────────────────────────────────

            public void PurgeByCount(long maxCount)
            {
                lock (_lock)
                {
                    // Count total messages across all segments
                    long total = CountAllMessages();
                    if (total <= maxCount) return;

                    long toRemove = total - maxCount;
                    var segKeysToDelete = new List<long>();

                    foreach (var kvp in _segments)
                    {
                        if (kvp.Key == _activeBaseOffset) break; // don't delete active segment
                        long segCount = CountMessagesInSegment(kvp.Value);
                        if (segCount <= toRemove)
                        {
                            segKeysToDelete.Add(kvp.Key);
                            toRemove -= segCount;
                        }
                        else break;
                    }

                    foreach (var baseOff in segKeysToDelete)
                    {
                        if (_segments.TryGetValue(baseOff, out var seg))
                        {
                            _segments.Remove(baseOff);
                            TryDeleteFile(seg.LogPath);
                            TryDeleteFile(seg.IdxPath);
                        }
                    }

                    UpdateEarliestOffset();
                }
            }

            /// <summary>Removes the oldest non-active segment. Returns bytes freed.</summary>
            public long PurgeOldestSegment()
            {
                lock (_lock)
                {
                    if (_segments.Count <= 1) return 0; // keep at least the active segment
                    var oldest = _segments.Values[0];
                    if (oldest.BaseOffset == _activeBaseOffset && _segments.Count > 1)
                        oldest = _segments.Values[1];
                    if (oldest.BaseOffset == _activeBaseOffset) return 0;

                    long size = 0;
                    if (File.Exists(oldest.LogPath)) size = new FileInfo(oldest.LogPath).Length;

                    _segments.Remove(oldest.BaseOffset);
                    TryDeleteFile(oldest.LogPath);
                    TryDeleteFile(oldest.IdxPath);
                    UpdateEarliestOffset();
                    return size;
                }
            }

            public long TotalSizeBytes
            {
                get
                {
                    lock (_lock)
                    {
                        long total = 0;
                        foreach (var seg in _segments.Values)
                            if (File.Exists(seg.LogPath)) total += new FileInfo(seg.LogPath).Length;
                        return total;
                    }
                }
            }

            public IReadOnlyList<HotSegmentDescriptor> GetClosedSegments(string topic, int partition)
            {
                lock (_lock)
                {
                    var segments = new List<HotSegmentDescriptor>();
                    foreach (var segment in _segments.Values)
                    {
                        if (segment.BaseOffset == _activeBaseOffset)
                            continue;

                        var first = ReadFirstMessageInSegment(segment);
                        var last = ReadLastMessageInSegment(segment);
                        if (first is null || last is null)
                            continue;

                        segments.Add(new HotSegmentDescriptor
                        {
                            Topic = topic,
                            Partition = partition,
                            SegmentId = $"segment-{segment.BaseOffset}",
                            StartOffset = first.Offset,
                            EndOffset = last.Offset,
                            SizeBytes = File.Exists(segment.LogPath) ? new FileInfo(segment.LogPath).Length : 0,
                            CreatedAt = first.Timestamp == default
                                ? File.GetCreationTimeUtc(segment.LogPath)
                                : new DateTimeOffset(first.Timestamp),
                        });
                    }

                    return segments;
                }
            }

            private long CountAllMessages()
            {
                long count = 0;
                foreach (var seg in _segments.Values)
                    count += CountMessagesInSegment(seg);
                return count;
            }

            private long CountMessagesInSegment(SegmentInfo seg)
            {
                long count = 0;
                using var reader = new FileStream(seg.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                while (reader.Position < reader.Length)
                {
                    if (TryReadRecord(reader) == null) break;
                    count++;
                }
                return count;
            }

            private void UpdateEarliestOffset()
            {
                if (_segments.Count > 0)
                {
                    var firstSeg = _segments.Values[0];
                    using var reader = new FileStream(firstSeg.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    var first = TryReadRecord(reader);
                    _earliestOffset = first?.Offset ?? -1;
                }
                else
                {
                    _earliestOffset = -1;
                }
            }

            // ── Segment management ─────────────────────────────────────────

            private void OpenNewSegment(long baseOffset)
            {
                _activeBaseOffset = baseOffset;
                var logPath = Path.Combine(_partDir, $"segment-{baseOffset}.log");
                var idxPath = Path.Combine(_partDir, $"segment-{baseOffset}.idx");

                _activeLog = new FileStream(logPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
                _activeLog.Seek(0, SeekOrigin.End);
                _activeIdx = new FileStream(idxPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
                _activeIdx.Seek(0, SeekOrigin.End);
                _bytesSinceLastIndex = 0;

                _segments[baseOffset] = new SegmentInfo { BaseOffset = baseOffset, LogPath = logPath, IdxPath = idxPath };
            }

            private void RollSegment()
            {
                CloseActiveSegment();
                OpenNewSegment(_nextOffset);
            }

            private void CloseActiveSegment()
            {
                _activeLog?.Flush();
                _activeLog?.Dispose();
                _activeLog = null;
                _activeIdx?.Flush();
                _activeIdx?.Dispose();
                _activeIdx = null;
            }

            // ── Index operations ───────────────────────────────────────────

            private void WriteIndexEntry(long offset, long filePosition)
            {
                Span<byte> buf = stackalloc byte[16];
                BinaryPrimitives.WriteInt64BigEndian(buf, offset);
                BinaryPrimitives.WriteInt64BigEndian(buf[8..], filePosition);
                _activeIdx.Write(buf);
                _activeIdx.Flush();
            }

            private static long LookupIndexPosition(SegmentInfo seg, long targetOffset)
            {
                if (!File.Exists(seg.IdxPath)) return 0;

                long bestPos = 0;
                using var idx = new FileStream(seg.IdxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                Span<byte> buf = stackalloc byte[16];

                while (idx.Read(buf) == 16)
                {
                    long indexedOffset = BinaryPrimitives.ReadInt64BigEndian(buf);
                    long indexedPos = BinaryPrimitives.ReadInt64BigEndian(buf[8..]);

                    if (indexedOffset <= targetOffset)
                        bestPos = indexedPos;
                    else
                        break;
                }

                return bestPos;
            }

            private long FindSegmentBase(long offset)
            {
                long found = -1;
                foreach (var baseOff in _segments.Keys)
                {
                    if (baseOff <= offset)
                        found = baseOff;
                    else
                        break;
                }
                return found >= 0 ? found : (_segments.Count > 0 ? _segments.Keys[0] : -1);
            }

            // ── Binary serialization ───────────────────────────────────────

            private static byte[] SerializeRecord(StoredMessage msg)
            {
                using var ms = new MemoryStream(256);

                // Placeholder for total length
                ms.Write(new byte[4], 0, 4);

                var buf8 = new byte[8];
                BinaryPrimitives.WriteInt64BigEndian(buf8, msg.Offset);
                ms.Write(buf8, 0, 8);

                BinaryPrimitives.WriteInt64BigEndian(buf8, msg.Timestamp.Ticks);
                ms.Write(buf8, 0, 8);

                WriteString(ms, msg.Key);
                WriteBytes(ms, msg.Value);
                WriteString(ms, msg.Headers != null && msg.Headers.Count > 0
                    ? JsonSerializer.Serialize(msg.Headers)
                    : null);
                WriteString(ms, msg.EventType);
                WriteString(ms, msg.EventId);

                // CRC32 placeholder (simplified: use length-based integrity for now)
                var crc = ComputeSimpleCrc(ms.GetBuffer(), 4, (int)ms.Position - 4);
                var buf4 = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(buf4, crc);
                ms.Write(buf4, 0, 4);

                // Write total length at start
                var totalLen = (int)ms.Position - 4;
                BinaryPrimitives.WriteInt32BigEndian(ms.GetBuffer().AsSpan(0, 4), totalLen);

                return ms.ToArray();
            }

            private static StoredMessage TryReadRecord(FileStream fs)
            {
                var buf4 = new byte[4];
                if (fs.Read(buf4, 0, 4) < 4) return null;
                int totalLen = BinaryPrimitives.ReadInt32BigEndian(buf4);
                if (totalLen <= 0 || totalLen > 100_000_000) return null; // sanity check

                var recordBytes = new byte[totalLen];
                int bytesRead = 0;
                while (bytesRead < totalLen)
                {
                    int n = fs.Read(recordBytes, bytesRead, totalLen - bytesRead);
                    if (n == 0) return null; // truncated
                    bytesRead += n;
                }

                using var reader = new MemoryStream(recordBytes);
                var buf8 = new byte[8];

                reader.Read(buf8, 0, 8);
                long offset = BinaryPrimitives.ReadInt64BigEndian(buf8);

                reader.Read(buf8, 0, 8);
                long ticks = BinaryPrimitives.ReadInt64BigEndian(buf8);

                string key = ReadString(reader);
                byte[] value = ReadBytes(reader);
                string headersJson = ReadString(reader);
                string eventType = ReadString(reader);
                string eventId = ReadString(reader);

                IReadOnlyDictionary<string, string> headers = null;
                if (!string.IsNullOrEmpty(headersJson))
                    headers = JsonSerializer.Deserialize<Dictionary<string, string>>(headersJson);

                return new StoredMessage
                {
                    Offset = offset,
                    Key = key,
                    Value = value,
                    Headers = headers,
                    Timestamp = new DateTime(ticks, DateTimeKind.Utc),
                    EventType = eventType,
                    EventId = eventId
                };
            }

            private static StoredMessage ReadLastMessageInSegment(SegmentInfo seg)
            {
                if (!File.Exists(seg.LogPath)) return null;

                StoredMessage last = null;
                using var reader = new FileStream(seg.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                while (reader.Position < reader.Length)
                {
                    var msg = TryReadRecord(reader);
                    if (msg == null) break;
                    last = msg;
                }
                return last;
            }

            private static StoredMessage ReadFirstMessageInSegment(SegmentInfo seg)
            {
                if (!File.Exists(seg.LogPath)) return null;

                using var reader = new FileStream(seg.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return TryReadRecord(reader);
            }

            // ── Binary helpers ─────────────────────────────────────────────

            private static void WriteString(MemoryStream ms, string value)
            {
                if (value == null)
                {
                    WriteInt(ms, 0);
                    return;
                }
                var bytes = Encoding.UTF8.GetBytes(value);
                WriteInt(ms, bytes.Length);
                ms.Write(bytes, 0, bytes.Length);
            }

            private static void WriteBytes(MemoryStream ms, byte[] value)
            {
                if (value == null)
                {
                    WriteInt(ms, 0);
                    return;
                }
                WriteInt(ms, value.Length);
                ms.Write(value, 0, value.Length);
            }

            private static void WriteInt(MemoryStream ms, int value)
            {
                var buf = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(buf, value);
                ms.Write(buf, 0, 4);
            }

            private static string ReadString(MemoryStream ms)
            {
                int len = ReadInt(ms);
                if (len <= 0) return null;
                var buf = new byte[len];
                ms.Read(buf, 0, len);
                return Encoding.UTF8.GetString(buf);
            }

            private static byte[] ReadBytes(MemoryStream ms)
            {
                int len = ReadInt(ms);
                if (len <= 0) return null;
                var buf = new byte[len];
                ms.Read(buf, 0, len);
                return buf;
            }

            private static int ReadInt(MemoryStream ms)
            {
                var buf = new byte[4];
                if (ms.Read(buf, 0, 4) < 4) return 0;
                return BinaryPrimitives.ReadInt32BigEndian(buf);
            }

            private static int ComputeSimpleCrc(byte[] data, int offset, int length)
            {
                // Simple Adler-32 variant for integrity checking
                uint a = 1, b = 0;
                for (int i = offset; i < offset + length; i++)
                {
                    a = (a + data[i]) % 65521;
                    b = (b + a) % 65521;
                }
                return (int)((b << 16) | a);
            }

            private static void TryDeleteFile(string path)
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch { /* best effort */ }
            }

            public void Dispose()
            {
                CloseActiveSegment();
            }
        }

        private sealed class SegmentInfo
        {
            public long BaseOffset { get; init; }
            public string LogPath { get; init; }
            public string IdxPath { get; init; }
        }
    }
}
