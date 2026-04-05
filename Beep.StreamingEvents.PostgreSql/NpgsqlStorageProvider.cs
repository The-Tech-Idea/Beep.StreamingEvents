using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IStreamStorageProvider"/> using dynamic per-partition tables.</summary>
    public sealed class NpgsqlStorageProvider : IStreamStorageProvider
    {
        public string ProviderName => "PostgreSQL";
        public bool SupportsPersistence => true;

        private readonly string _connectionString;
        private volatile bool _schemasInitialized;
        private readonly ConcurrentDictionary<string, TopicCache> _topicCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<(string, int), long> _nextOffsets = new();

        public NpgsqlStorageProvider(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlStorageProvider(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        private Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString);
            return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            await EnsureMetaTablesAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT name,partition_count,config_json,created_at FROM topics;";
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var name = r.GetString(0); var pc = r.GetInt32(1);
                var cfg = JsonSerializer.Deserialize<TopicStorageConfig>(r.GetString(2)) ?? TopicStorageConfig.Default;
                _topicCache[name] = new TopicCache(name, pc, cfg, DateTime.Parse(r.GetString(3)));
                r.Close();
                for (int p = 0; p < pc; p++)
                {
                    await EnsurePartitionTableAsync(conn, name, p, cancellationToken).ConfigureAwait(false);
                    await using var cnt = conn.CreateCommand();
                    cnt.CommandText = $"SELECT COALESCE(MAX(offset),-1) FROM {TableName(name, p)};";
                    var mx = await cnt.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                    _nextOffsets[(name, p)] = Convert.ToInt64(mx) + 1;
                }
                break; // workaround: re-execute per row
            }
        }

        public async Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken cancellationToken = default)
        {
            config ??= TopicStorageConfig.Default;
            await EnsureMetaTablesAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO topics(name,partition_count,config_json,created_at) VALUES(@n,@p,@c,@t) ON CONFLICT(name) DO NOTHING;";
            cmd.Parameters.AddWithValue("@n", topic); cmd.Parameters.AddWithValue("@p", partitionCount);
            cmd.Parameters.AddWithValue("@c", JsonSerializer.Serialize(config)); cmd.Parameters.AddWithValue("@t", DateTime.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            for (int p = 0; p < partitionCount; p++) { await EnsurePartitionTableAsync(conn, topic, p, cancellationToken).ConfigureAwait(false); _nextOffsets[(topic, p)] = 0; }
            _topicCache[topic] = new TopicCache(topic, partitionCount, config, DateTime.UtcNow);
        }

        public async Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topicCache.TryRemove(topic, out var cache)) return;
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            for (int p = 0; p < cache.PartitionCount; p++)
            {
                await using var drop = conn.CreateCommand();
                drop.CommandText = $"DROP TABLE IF EXISTS {TableName(topic, p)};";
                await drop.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                _nextOffsets.TryRemove((topic, p), out _);
            }
            await using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM topics WHERE name=@n; DELETE FROM consumer_offsets WHERE topic=@n;";
            del.Parameters.AddWithValue("@n", topic);
            await del.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
            => Task.FromResult(_topicCache.ContainsKey(topic));

        public Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(_topicCache.Keys.ToList());

        public Task<StoredTopicMetadata> GetTopicMetadataAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topicCache.TryGetValue(topic, out var cache)) return Task.FromResult<StoredTopicMetadata>(null!);
            var hwms = new Dictionary<int, long>();
            for (int p = 0; p < cache.PartitionCount; p++) hwms[p] = _nextOffsets.GetValueOrDefault((topic, p), 0) - 1;
            return Task.FromResult(new StoredTopicMetadata { TopicName = topic, PartitionCount = cache.PartitionCount, Config = cache.Config, CreatedAt = cache.CreatedAt, PartitionHighWatermarks = hwms });
        }

        public async Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);
            long offset = _nextOffsets.AddOrUpdate((topic, partition), 0, (_, v) => v);
            _nextOffsets[(topic, partition)] = offset + 1;
            message.Offset = offset;
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await InsertMessageAsync(conn, TableName(topic, partition), message, cancellationToken).ConfigureAwait(false);
            return offset;
        }

        public async Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken = default)
        {
            if (messages.Count == 0) return -1;
            ValidateTopicPartition(topic, partition);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            long last = -1;
            foreach (var msg in messages)
            {
                long offset = _nextOffsets.AddOrUpdate((topic, partition), 0, (_, v) => v);
                _nextOffsets[(topic, partition)] = offset + 1;
                msg.Offset = offset; last = offset;
                await InsertMessageAsync(conn, TableName(topic, partition), msg, cancellationToken).ConfigureAwait(false);
            }
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return last;
        }

        public async Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT offset,key,value,headers_json,timestamp,event_type,event_id FROM {TableName(topic, partition)} WHERE offset>=@f ORDER BY offset LIMIT @m;";
            cmd.Parameters.AddWithValue("@f", fromOffset); cmd.Parameters.AddWithValue("@m", maxCount);
            var results = new List<StoredMessage>();
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false)) results.Add(ReadMessage(r));
            return results;
        }

        public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);
            return Task.FromResult(_nextOffsets.GetValueOrDefault((topic, partition), 0) - 1);
        }

        public async Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COALESCE(MIN(offset),-1) FROM {TableName(topic, partition)};";
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
        }

        public async Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default)
        {
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO consumer_offsets(consumer_group,topic,partition,committed_offset) VALUES(@g,@t,@p,@o)
                ON CONFLICT(consumer_group,topic,partition) DO UPDATE SET committed_offset=EXCLUDED.committed_offset;";
            cmd.Parameters.AddWithValue("@g", consumerGroup); cmd.Parameters.AddWithValue("@t", topic);
            cmd.Parameters.AddWithValue("@p", partition); cmd.Parameters.AddWithValue("@o", offset);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default)
        {
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT committed_offset FROM consumer_offsets WHERE consumer_group=@g AND topic=@t AND partition=@p;";
            cmd.Parameters.AddWithValue("@g", consumerGroup); cmd.Parameters.AddWithValue("@t", topic); cmd.Parameters.AddWithValue("@p", partition);
            var r = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return r is not null && r is not DBNull ? Convert.ToInt64(r) : -1L;
        }

        public async Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string topic, CancellationToken cancellationToken = default)
        {
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT consumer_group,topic,partition,committed_offset FROM consumer_offsets WHERE topic=@t;";
            cmd.Parameters.AddWithValue("@t", topic);
            var results = new List<ConsumerGroupOffsetInfo>();
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
                results.Add(new ConsumerGroupOffsetInfo { ConsumerGroup=r.GetString(0), Topic=r.GetString(1), Partition=r.GetInt32(2), CommittedOffset=r.GetInt64(3) });
            return results;
        }

        public async Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topicCache.TryGetValue(topic, out var cache)) return;
            if (!cache.Config.HasRetentionPolicy) return;

            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);

            for (int p = 0; p < cache.PartitionCount; p++)
            {
                var tbl = TableName(topic, p);

                if (cache.Config.RetentionPeriod.HasValue)
                {
                    var cutoff = DateTime.UtcNow.Subtract(cache.Config.RetentionPeriod.Value).ToString("O");
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = $"DELETE FROM {tbl} WHERE timestamp < @c;";
                    cmd.Parameters.AddWithValue("@c", cutoff);
                    await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                if (cache.Config.MaxMessageCount.HasValue)
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = $@"
                        DELETE FROM {tbl} WHERE offset NOT IN (
                            SELECT offset FROM {tbl} ORDER BY offset DESC LIMIT @maxCount
                        );";
                    cmd.Parameters.AddWithValue("@maxCount", cache.Config.MaxMessageCount.Value);
                    await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            // Size-based retention
            if (cache.Config.MaxSizeBytes.HasValue)
            {
                long totalSize = 0;
                for (int p = 0; p < cache.PartitionCount; p++)
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = $"SELECT COALESCE(SUM(OCTET_LENGTH(value)), 0) FROM {TableName(topic, p)};";
                    totalSize += Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
                }

                for (int p = 0; p < cache.PartitionCount && totalSize > cache.Config.MaxSizeBytes.Value; p++)
                {
                    var tbl = TableName(topic, p);
                    long count = 0;
                    await using (var cntCmd = conn.CreateCommand())
                    {
                        cntCmd.CommandText = $"SELECT COUNT(*) FROM {tbl};";
                        count = Convert.ToInt64(await cntCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
                    }
                    long deleteCount = Math.Max(1, count / 10);
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = $"DELETE FROM {tbl} WHERE offset IN (SELECT offset FROM {tbl} ORDER BY offset ASC LIMIT @n);";
                    cmd.Parameters.AddWithValue("@n", deleteCount);
                    await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

                    // Recalculate total
                    totalSize = 0;
                    for (int pp = 0; pp < cache.PartitionCount; pp++)
                    {
                        await using var sCmd = conn.CreateCommand();
                        sCmd.CommandText = $"SELECT COALESCE(SUM(OCTET_LENGTH(value)), 0) FROM {TableName(topic, pp)};";
                        totalSize += Convert.ToInt64(await sCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
                    }
                }
            }
        }

        public ValueTask DisposeAsync() { _topicCache.Clear(); _nextOffsets.Clear(); return ValueTask.CompletedTask; }

        private void ValidateTopicPartition(string topic, int partition)
        {
            if (!_topicCache.TryGetValue(topic, out var cache)) throw new InvalidOperationException($"Topic '{topic}' does not exist.");
            if (partition < 0 || partition >= cache.PartitionCount) throw new ArgumentOutOfRangeException(nameof(partition));
        }

        private static string TableName(string topic, int partition)
            => $"msgs_{string.Join("", topic.Select(c => char.IsLetterOrDigit(c) ? c : '_'))}_{partition}";

        private async Task EnsurePartitionTableAsync(NpgsqlConnection conn, string topic, int partition, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"CREATE TABLE IF NOT EXISTS {TableName(topic, partition)}(
                offset BIGINT PRIMARY KEY, key TEXT, value BYTEA, headers_json TEXT,
                timestamp TEXT NOT NULL, event_type TEXT, event_id TEXT);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        private static async Task InsertMessageAsync(NpgsqlConnection conn, string tbl, StoredMessage msg, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"INSERT INTO {tbl}(offset,key,value,headers_json,timestamp,event_type,event_id) VALUES(@o,@k,@v,@h,@t,@et,@ei);";
            cmd.Parameters.AddWithValue("@o", msg.Offset); cmd.Parameters.AddWithValue("@k", (object?)msg.Key ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@v", (object?)msg.Value ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@h", msg.Headers is { Count: > 0 } ? JsonSerializer.Serialize(msg.Headers) : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@t", msg.Timestamp.ToString("O")); cmd.Parameters.AddWithValue("@et", (object?)msg.EventType ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ei", (object?)msg.EventId ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        private static StoredMessage ReadMessage(NpgsqlDataReader r)
        {
            var hJson = r.IsDBNull(3) ? null : r.GetString(3);
            return new StoredMessage
            {
                Offset = r.GetInt64(0), Key = r.IsDBNull(1) ? null : r.GetString(1),
                Value = r.IsDBNull(2) ? null : (byte[])r.GetValue(2),
                Headers = hJson is not null ? JsonSerializer.Deserialize<Dictionary<string,string>>(hJson) : null,
                Timestamp = DateTime.Parse(r.GetString(4)).ToUniversalTime(),
                EventType = r.IsDBNull(5) ? null : r.GetString(5), EventId = r.IsDBNull(6) ? null : r.GetString(6)
            };
        }

        private async Task EnsureMetaTablesAsync(CancellationToken ct)
        {
            if (_schemasInitialized) return;
            await using var conn = await OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS topics(name TEXT PRIMARY KEY,partition_count INT NOT NULL,config_json TEXT NOT NULL,created_at TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS consumer_offsets(consumer_group TEXT NOT NULL,topic TEXT NOT NULL,partition INT NOT NULL,committed_offset BIGINT NOT NULL,PRIMARY KEY(consumer_group,topic,partition));";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _schemasInitialized = true;
        }

        private sealed record TopicCache(string TopicName, int PartitionCount, TopicStorageConfig Config, DateTime CreatedAt);
    }
}

