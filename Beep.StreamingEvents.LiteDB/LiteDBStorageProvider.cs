using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IStreamStorageProvider"/> using embedded NoSQL storage.
    /// One LiteDB database file per provider instance.
    /// <para>
    /// Collections:
    /// <code>
    /// _topics               — topic metadata documents
    /// msg_{topic}_{part}    — message documents per partition
    /// _consumer_offsets     — consumer group offset documents
    /// </code>
    /// </para>
    /// </summary>
    public sealed class LiteDBStorageProvider : IStreamStorageProvider
    {
        public string ProviderName => "LiteDB";
        public bool SupportsPersistence => true;

        private readonly string _connectionString;
        private LiteDatabase _db;

        // topic → cached metadata
        private readonly ConcurrentDictionary<string, TopicCache> _topicCache = new(StringComparer.OrdinalIgnoreCase);
        // (topic, partition) → next offset
        private readonly ConcurrentDictionary<(string, int), long> _nextOffsets = new();

        private const string TopicsCollection = "_topics";
        private const string OffsetsCollection = "_consumer_offsets";

        public LiteDBStorageProvider(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        /// <summary>
        /// Creates a provider from a <see cref="BeepStreamConfigFile"/>.
        /// </summary>
        public LiteDBStorageProvider(BeepStreamConfigFile config)
        {
            _connectionString = config.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared");
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────

        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            _db = new LiteDatabase(_connectionString);

            // Recover existing topics
            var topics = _db.GetCollection<TopicDoc>(TopicsCollection);
            foreach (var doc in topics.FindAll())
            {
                var config = !string.IsNullOrEmpty(doc.ConfigJson)
                    ? JsonSerializer.Deserialize<TopicStorageConfig>(doc.ConfigJson) ?? TopicStorageConfig.Default
                    : TopicStorageConfig.Default;

                _topicCache[doc.Name] = new TopicCache(doc.Name, doc.PartitionCount, config, doc.CreatedAt);

                // Recover next offsets per partition
                for (int p = 0; p < doc.PartitionCount; p++)
                {
                    var col = _db.GetCollection<MessageDoc>(CollectionName(doc.Name, p));
                    col.EnsureIndex(x => x.Offset);
                    long maxOffset = col.Count() > 0 ? col.Max(x => x.Offset) : -1;
                    _nextOffsets[(doc.Name, p)] = maxOffset + 1;
                }
            }

            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            _topicCache.Clear();
            _nextOffsets.Clear();
            _db?.Dispose();
            _db = null;
            await Task.CompletedTask;
        }

        // ── Topic management ──────────────────────────────────────────────────

        public Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(topic))
                throw new ArgumentException("Topic name cannot be empty.", nameof(topic));
            if (partitionCount < 1)
                throw new ArgumentOutOfRangeException(nameof(partitionCount));

            config ??= TopicStorageConfig.Default;
            var now = DateTime.UtcNow;

            var topics = _db.GetCollection<TopicDoc>(TopicsCollection);
            topics.Insert(new TopicDoc
            {
                Name = topic,
                PartitionCount = partitionCount,
                ConfigJson = JsonSerializer.Serialize(config),
                CreatedAt = now
            });

            for (int p = 0; p < partitionCount; p++)
            {
                var col = _db.GetCollection<MessageDoc>(CollectionName(topic, p));
                col.EnsureIndex(x => x.Offset);
                _nextOffsets[(topic, p)] = 0;
            }

            _topicCache[topic] = new TopicCache(topic, partitionCount, config, now);
            return Task.CompletedTask;
        }

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topicCache.TryRemove(topic, out var cache)) return Task.CompletedTask;

            var topics = _db.GetCollection<TopicDoc>(TopicsCollection);
            topics.Delete(topic);

            for (int p = 0; p < cache.PartitionCount; p++)
            {
                _db.DropCollection(CollectionName(topic, p));
                _nextOffsets.TryRemove((topic, p), out _);
            }

            // Remove consumer offsets for this topic
            var offsets = _db.GetCollection<OffsetDoc>(OffsetsCollection);
            offsets.DeleteMany(x => x.Topic == topic);

            return Task.CompletedTask;
        }

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
            => Task.FromResult(_topicCache.ContainsKey(topic));

        public Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(_topicCache.Keys.ToList());

        public Task<StoredTopicMetadata> GetTopicMetadataAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topicCache.TryGetValue(topic, out var cache))
                return Task.FromResult<StoredTopicMetadata>(null);

            var hwms = new Dictionary<int, long>();
            for (int p = 0; p < cache.PartitionCount; p++)
                hwms[p] = _nextOffsets.GetValueOrDefault((topic, p), 0) - 1;

            return Task.FromResult(new StoredTopicMetadata
            {
                TopicName = topic,
                PartitionCount = cache.PartitionCount,
                Config = cache.Config,
                CreatedAt = cache.CreatedAt,
                PartitionHighWatermarks = hwms
            });
        }

        // ── Message storage ───────────────────────────────────────────────────

        public Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);

            long offset = _nextOffsets.AddOrUpdate((topic, partition), 0, (_, v) => v);
            _nextOffsets[(topic, partition)] = offset + 1;
            message.Offset = offset;

            var col = _db.GetCollection<MessageDoc>(CollectionName(topic, partition));
            col.Insert(ToDoc(message));

            return Task.FromResult(offset);
        }

        public Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);
            if (messages.Count == 0) return Task.FromResult(-1L);

            var col = _db.GetCollection<MessageDoc>(CollectionName(topic, partition));
            long lastOffset = -1;

            var docs = new List<MessageDoc>(messages.Count);
            foreach (var msg in messages)
            {
                long offset = _nextOffsets.AddOrUpdate((topic, partition), 0, (_, v) => v);
                _nextOffsets[(topic, partition)] = offset + 1;
                msg.Offset = offset;
                docs.Add(ToDoc(msg));
                lastOffset = offset;
            }

            col.InsertBulk(docs);
            return Task.FromResult(lastOffset);
        }

        public Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);

            var col = _db.GetCollection<MessageDoc>(CollectionName(topic, partition));
            var docs = col.Find(Query.GTE("Offset", fromOffset), limit: maxCount).ToList();

            var result = docs.Select(FromDoc).ToList();
            return Task.FromResult<IReadOnlyList<StoredMessage>>(result);
        }

        public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);
            return Task.FromResult(_nextOffsets.GetValueOrDefault((topic, partition), 0) - 1);
        }

        public Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);

            var col = _db.GetCollection<MessageDoc>(CollectionName(topic, partition));
            if (col.Count() == 0)
                return Task.FromResult(-1L);

            var min = col.Min(x => x.Offset);
            return Task.FromResult((long)min);
        }

        // ── Consumer group offsets ────────────────────────────────────────────

        public Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<OffsetDoc>(OffsetsCollection);
            var id = OffsetId(consumerGroup, topic, partition);

            var existing = col.FindById(id);
            if (existing != null)
            {
                existing.CommittedOffset = offset;
                col.Update(existing);
            }
            else
            {
                col.Insert(new OffsetDoc
                {
                    Id = id,
                    ConsumerGroup = consumerGroup,
                    Topic = topic,
                    Partition = partition,
                    CommittedOffset = offset
                });
            }

            return Task.CompletedTask;
        }

        public Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<OffsetDoc>(OffsetsCollection);
            var doc = col.FindById(OffsetId(consumerGroup, topic, partition));
            return Task.FromResult(doc?.CommittedOffset ?? -1L);
        }

        public Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<OffsetDoc>(OffsetsCollection);
            var docs = col.Find(x => x.ConsumerGroup == consumerGroup).ToList();

            var result = docs.Select(d => new ConsumerGroupOffsetInfo
            {
                ConsumerGroup = d.ConsumerGroup,
                Topic = d.Topic,
                Partition = d.Partition,
                CommittedOffset = d.CommittedOffset
            }).ToList();

            return Task.FromResult<IReadOnlyList<ConsumerGroupOffsetInfo>>(result);
        }

        // ── Retention ─────────────────────────────────────────────────────────

        public Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topicCache.TryGetValue(topic, out var cache)) return Task.CompletedTask;
            var config = cache.Config;

            if (!config.HasRetentionPolicy && !config.IsCompacted) return Task.CompletedTask;

            for (int p = 0; p < cache.PartitionCount; p++)
            {
                var col = _db.GetCollection<MessageDoc>(CollectionName(topic, p));

                if (config.RetentionPeriod.HasValue)
                {
                    var cutoff = DateTime.UtcNow - config.RetentionPeriod.Value;
                    col.DeleteMany(x => x.Timestamp < cutoff);
                }

                if (config.MaxMessageCount.HasValue)
                {
                    long count = col.Count();
                    if (count > config.MaxMessageCount.Value)
                    {
                        long toRemove = count - config.MaxMessageCount.Value;
                        var oldestOffsets = col.Query()
                            .OrderBy(x => x.Offset)
                            .Limit((int)Math.Min(toRemove, int.MaxValue))
                            .ToList()
                            .Select(x => x.Offset)
                            .ToList();

                        foreach (var off in oldestOffsets)
                            col.DeleteMany(x => x.Offset == off);
                    }
                }

                if (config.IsCompacted)
                {
                    // Keep only latest per key
                    var allDocs = col.FindAll().ToList();
                    var toKeep = new HashSet<long>();

                    foreach (var group in allDocs.Where(d => d.Key != null).GroupBy(d => d.Key))
                        toKeep.Add(group.OrderByDescending(d => d.Offset).First().Offset);

                    // Also keep all null-key messages
                    foreach (var d in allDocs.Where(d => d.Key == null))
                        toKeep.Add(d.Offset);

                    var toDelete = allDocs.Where(d => !toKeep.Contains(d.Offset)).Select(d => d.Offset).ToList();
                    foreach (var off in toDelete)
                        col.DeleteMany(x => x.Offset == off);
                }
            }

            // Size-based retention
            if (config.MaxSizeBytes.HasValue)
            {
                long totalSize = 0;
                for (int p = 0; p < cache.PartitionCount; p++)
                {
                    var col = _db.GetCollection<MessageDoc>(CollectionName(topic, p));
                    totalSize += col.Query().ToList().Sum(d => (long)(d.Value?.Length ?? 0));
                }

                if (totalSize > config.MaxSizeBytes.Value)
                {
                    for (int p = 0; p < cache.PartitionCount && totalSize > config.MaxSizeBytes.Value; p++)
                    {
                        var col = _db.GetCollection<MessageDoc>(CollectionName(topic, p));
                        var oldest = col.Query().OrderBy(x => x.Offset).Limit(1).FirstOrDefault();
                        if (oldest != null)
                        {
                            totalSize -= oldest.Value?.Length ?? 0;
                            col.DeleteMany(x => x.Offset == oldest.Offset);
                        }
                    }
                }
            }

            return Task.CompletedTask;
        }

        // ── Internal helpers ──────────────────────────────────────────────────

        private static string CollectionName(string topic, int partition)
            => $"msg_{Sanitize(topic)}_{partition}";

        private static string Sanitize(string name)
            => name.Replace('-', '_').Replace('.', '_').Replace(' ', '_');

        private static string OffsetId(string consumerGroup, string topic, int partition)
            => $"{consumerGroup}::{topic}::{partition}";

        private void ValidateTopicPartition(string topic, int partition)
        {
            if (!_topicCache.TryGetValue(topic, out var cache))
                throw new InvalidOperationException($"Topic '{topic}' does not exist.");
            if (partition < 0 || partition >= cache.PartitionCount)
                throw new ArgumentOutOfRangeException(nameof(partition));
        }

        private static MessageDoc ToDoc(StoredMessage msg) => new()
        {
            Offset = msg.Offset,
            Key = msg.Key,
            Value = msg.Value,
            HeadersJson = msg.Headers != null && msg.Headers.Count > 0
                ? JsonSerializer.Serialize(msg.Headers)
                : null,
            Timestamp = msg.Timestamp,
            EventType = msg.EventType,
            EventId = msg.EventId
        };

        private static StoredMessage FromDoc(MessageDoc doc)
        {
            IReadOnlyDictionary<string, string> headers = null;
            if (!string.IsNullOrEmpty(doc.HeadersJson))
                headers = JsonSerializer.Deserialize<Dictionary<string, string>>(doc.HeadersJson);

            return new StoredMessage
            {
                Offset = doc.Offset,
                Key = doc.Key,
                Value = doc.Value,
                Headers = headers,
                Timestamp = doc.Timestamp,
                EventType = doc.EventType,
                EventId = doc.EventId
            };
        }

        // ── LiteDB document types ────────────────────────────────────────────

        private class TopicDoc
        {
            [BsonId]
            public string Name { get; set; }
            public int PartitionCount { get; set; }
            public string ConfigJson { get; set; }
            public DateTime CreatedAt { get; set; }
        }

        private class MessageDoc
        {
            [BsonId]
            public long Offset { get; set; }
            public string Key { get; set; }
            public byte[] Value { get; set; }
            public string HeadersJson { get; set; }
            public DateTime Timestamp { get; set; }
            public string EventType { get; set; }
            public string EventId { get; set; }
        }

        private class OffsetDoc
        {
            [BsonId]
            public string Id { get; set; }
            public string ConsumerGroup { get; set; }
            public string Topic { get; set; }
            public int Partition { get; set; }
            public long CommittedOffset { get; set; }
        }

        private sealed record TopicCache(string TopicName, int PartitionCount, TopicStorageConfig Config, DateTime CreatedAt);
    }
}
