using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Redis-backed <see cref="IStreamStorageProvider"/>.
    /// Messages stored as Redis Lists; timestamp index as Sorted Sets for retention.
    /// </summary>
    public sealed class RedisStorageProvider : IStreamStorageProvider
    {
        public string ProviderName => "Redis";
        public bool SupportsPersistence => true;

        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        // in-memory next-offset cache (initialized from DB on InitializeAsync)
        private readonly ConcurrentDictionary<(string, int), long> _nextOffsets = new();

        public RedisStorageProvider(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisStorageProvider(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        // ── Keys ─────────────────────────────────────────────────────────────
        private static string TopicsSetKey => "beep:topics";
        private static string TopicMetaKey(string t) => $"beep:topic:meta:{t}";
        private static string MsgKey(string t, int p) => $"beep:msgs:{t}:{p}";
        private static string TsKey(string t, int p) => $"beep:ts:{t}:{p}";
        private static string OffsetKey(string cg, string t, int p) => $"beep:coff:{cg}:{t}:{p}";

        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            var names = await Db.SetMembersAsync(TopicsSetKey).ConfigureAwait(false);
            foreach (var name in names)
            {
                var d = (await Db.HashGetAllAsync(TopicMetaKey((string)name!)).ConfigureAwait(false)).ToDictionary();
                if (!int.TryParse(d.TryGetValue("partition_count", out var pcv) ? (string?)pcv : "1", out var pc)) pc = 1;
                for (int p = 0; p < pc; p++)
                    _nextOffsets[((string)name!, p)] = await Db.ListLengthAsync(MsgKey((string)name!, p)).ConfigureAwait(false);
            }
        }

        public async Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken cancellationToken = default)
        {
            config ??= TopicStorageConfig.Default;
            await Db.HashSetAsync(TopicMetaKey(topic), new HashEntry[] {
                new("partition_count", partitionCount), new("config_json", JsonSerializer.Serialize(config)),
                new("created_at", DateTime.UtcNow.ToString("O")) }).ConfigureAwait(false);
            await Db.SetAddAsync(TopicsSetKey, topic).ConfigureAwait(false);
            for (int p = 0; p < partitionCount; p++) _nextOffsets[(topic, p)] = 0;
        }

        public async Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            var d = (await Db.HashGetAllAsync(TopicMetaKey(topic)).ConfigureAwait(false)).ToDictionary();
            int pc = int.TryParse(d.TryGetValue("partition_count", out var pcv) ? (string?)pcv : "1", out var pci) ? pci : 1;
            var keys = new List<RedisKey> { TopicMetaKey(topic) };
            for (int p = 0; p < pc; p++) { keys.Add(MsgKey(topic, p)); keys.Add(TsKey(topic, p)); _nextOffsets.TryRemove((topic, p), out _); }
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            foreach (var k in server.Keys(pattern: $"beep:coff:*:{topic}:*")) keys.Add(k);
            await Db.KeyDeleteAsync(keys.ToArray()).ConfigureAwait(false);
            await Db.SetRemoveAsync(TopicsSetKey, topic).ConfigureAwait(false);
        }

        public async Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
            => await Db.SetContainsAsync(TopicsSetKey, topic).ConfigureAwait(false);

        public async Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken cancellationToken = default)
            => (await Db.SetMembersAsync(TopicsSetKey).ConfigureAwait(false)).Select(v => (string)v!).ToList();

        public async Task<StoredTopicMetadata> GetTopicMetadataAsync(string topic, CancellationToken cancellationToken = default)
        {
            var d = (await Db.HashGetAllAsync(TopicMetaKey(topic)).ConfigureAwait(false)).ToDictionary();
            if (d.Count == 0) return null!;
            int pc = int.TryParse(d.TryGetValue("partition_count", out var pcv) ? (string?)pcv : "1", out var pci) ? pci : 1;
            var config = d.TryGetValue("config_json", out var cj) && cj.HasValue
                ? JsonSerializer.Deserialize<TopicStorageConfig>((string)cj!) ?? TopicStorageConfig.Default : TopicStorageConfig.Default;
            var hwms = new Dictionary<int, long>();
            for (int p = 0; p < pc; p++) hwms[p] = _nextOffsets.GetValueOrDefault((topic, p), 0) - 1;
            return new StoredTopicMetadata
            {
                TopicName = topic, PartitionCount = pc, Config = config,
                CreatedAt = d.TryGetValue("created_at", out var ca) ? DateTime.Parse((string)ca!) : DateTime.UtcNow,
                PartitionHighWatermarks = hwms
            };
        }

        public async Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken cancellationToken = default)
        {
            long offset = _nextOffsets.AddOrUpdate((topic, partition), 0, (_, v) => v);
            _nextOffsets[(topic, partition)] = offset + 1;
            message.Offset = offset;
            var json = JsonSerializer.Serialize(message);
            await Db.ListRightPushAsync(MsgKey(topic, partition), json).ConfigureAwait(false);
            await Db.SortedSetAddAsync(TsKey(topic, partition), offset.ToString(), message.Timestamp.Ticks).ConfigureAwait(false);
            return offset;
        }

        public async Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken = default)
        {
            if (messages.Count == 0) return -1;
            long lastOffset = -1;
            foreach (var msg in messages) lastOffset = await AppendAsync(topic, partition, msg, cancellationToken).ConfigureAwait(false);
            return lastOffset;
        }

        public async Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken cancellationToken = default)
        {
            var values = await Db.ListRangeAsync(MsgKey(topic, partition), fromOffset, fromOffset + maxCount - 1).ConfigureAwait(false);
            return values.Where(v => v.HasValue).Select(v => JsonSerializer.Deserialize<StoredMessage>((string)v!)!).ToList();
        }

        public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
            => Task.FromResult(_nextOffsets.GetValueOrDefault((topic, partition), 0) - 1);

        public Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
            => Task.FromResult(_nextOffsets.GetValueOrDefault((topic, partition), 0) == 0 ? -1L : 0L);

        public async Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default)
            => await Db.StringSetAsync(OffsetKey(consumerGroup, topic, partition), offset.ToString()).ConfigureAwait(false);

        public async Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default)
        {
            var val = (string?)await Db.StringGetAsync(OffsetKey(consumerGroup, topic, partition)).ConfigureAwait(false);
            return long.TryParse(val, out var n) ? n : -1L;
        }

        public async Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string topic, CancellationToken cancellationToken = default)
        {
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            var results = new List<ConsumerGroupOffsetInfo>();
            foreach (var key in server.Keys(pattern: $"beep:coff:*:{topic}:*"))
            {
                var parts = ((string)key!).Split(':');
                if (parts.Length < 5) continue;
                var val = (string?)await Db.StringGetAsync(key).ConfigureAwait(false);
                if (long.TryParse(val, out var off))
                    results.Add(new ConsumerGroupOffsetInfo { ConsumerGroup = parts[2], Topic = parts[3], Partition = int.Parse(parts[4]), CommittedOffset = off });
            }
            return results;
        }

        public async Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        {
            var d = (await Db.HashGetAllAsync(TopicMetaKey(topic)).ConfigureAwait(false)).ToDictionary();
            if (!d.TryGetValue("config_json", out var cj)) return;
            var config = JsonSerializer.Deserialize<TopicStorageConfig>((string)cj!) ?? TopicStorageConfig.Default;
            if (!config.HasRetentionPolicy) return;
            int pc = int.TryParse(d.TryGetValue("partition_count", out var pcv) ? (string?)pcv : "1", out var pci) ? pci : 1;

            for (int p = 0; p < pc; p++)
            {
                // Time-based retention
                if (config.RetentionPeriod.HasValue)
                {
                    var cutoffTicks = new DateTimeOffset(DateTime.UtcNow.Subtract(config.RetentionPeriod.Value)).UtcTicks;
                    var expired = await Db.SortedSetRangeByScoreAsync(TsKey(topic, p), double.NegativeInfinity, cutoffTicks).ConfigureAwait(false);
                    if (expired.Length > 0)
                    {
                        long maxExpired = expired.Select(v => long.TryParse((string?)v, out var x) ? x : -1L).Max();
                        await Db.ListTrimAsync(MsgKey(topic, p), maxExpired + 1, -1).ConfigureAwait(false);
                        await Db.SortedSetRemoveRangeByScoreAsync(TsKey(topic, p), double.NegativeInfinity, cutoffTicks).ConfigureAwait(false);
                    }
                }

                // Count-based retention
                if (config.MaxMessageCount.HasValue)
                {
                    long listLen = await Db.ListLengthAsync(MsgKey(topic, p)).ConfigureAwait(false);
                    if (listLen > config.MaxMessageCount.Value)
                    {
                        long excess = listLen - config.MaxMessageCount.Value;
                        // Trim from the left (oldest)
                        await Db.ListTrimAsync(MsgKey(topic, p), excess, -1).ConfigureAwait(false);
                        // Also trim the sorted set timestamp index
                        await Db.SortedSetRemoveRangeByRankAsync(TsKey(topic, p), 0, excess - 1).ConfigureAwait(false);
                    }
                }
            }

            // Size-based retention
            if (config.MaxSizeBytes.HasValue)
            {
                long totalSize = 0;
                for (int p = 0; p < pc; p++)
                {
                    var memUsage = await Db.ExecuteAsync("MEMORY", "USAGE", MsgKey(topic, p)).ConfigureAwait(false);
                    totalSize += (long?)memUsage ?? 0;
                }

                for (int p = 0; p < pc && totalSize > config.MaxSizeBytes.Value; p++)
                {
                    long listLen = await Db.ListLengthAsync(MsgKey(topic, p)).ConfigureAwait(false);
                    long deleteCount = Math.Max(1, listLen / 10);
                    await Db.ListTrimAsync(MsgKey(topic, p), deleteCount, -1).ConfigureAwait(false);
                    await Db.SortedSetRemoveRangeByRankAsync(TsKey(topic, p), 0, deleteCount - 1).ConfigureAwait(false);

                    totalSize = 0;
                    for (int pp = 0; pp < pc; pp++)
                    {
                        var memUsage = await Db.ExecuteAsync("MEMORY", "USAGE", MsgKey(topic, pp)).ConfigureAwait(false);
                        totalSize += (long?)memUsage ?? 0;
                    }
                }
            }
        }

        public ValueTask DisposeAsync() { (_mux as IDisposable)?.Dispose(); return ValueTask.CompletedTask; }
    }
}

