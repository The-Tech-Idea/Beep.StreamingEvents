using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IStreamStorageProvider"/> using WAL mode for concurrent readers
    /// and append-only inserts.  One SQLite database per provider instance.
    /// <para>
    /// Tables:
    /// <code>
    /// topics          (name TEXT PK, partition_count INT, config_json TEXT, created_at TEXT)
    /// messages_{topic}_{partition}  (offset INT PK, key TEXT, value BLOB, headers_json TEXT, timestamp TEXT, event_type TEXT, event_id TEXT)
    /// consumer_offsets (consumer_group TEXT, topic TEXT, partition INT, committed_offset INT, PRIMARY KEY(consumer_group, topic, partition))
    /// </code>
    /// </para>
    /// </summary>
    public sealed class SQLiteStorageProvider : IStreamStorageProvider
    {
        public string ProviderName => "SQLite";
        public bool SupportsPersistence => true;

        private readonly string _connectionString;
        private readonly int _maxBatchSize;

        // topic → partition count (in-memory cache of topic metadata)
        private readonly ConcurrentDictionary<string, TopicCache> _topicCache = new(StringComparer.OrdinalIgnoreCase);
        // (topic, partition) → next offset
        private readonly ConcurrentDictionary<(string, int), long> _nextOffsets = new();

        public SQLiteStorageProvider(string connectionString, int maxBatchSize = 1000)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _maxBatchSize = maxBatchSize;
        }

        /// <summary>
        /// Creates a provider from a <see cref="BeepStreamConfigFile"/>.
        /// </summary>
        public SQLiteStorageProvider(BeepStreamConfigFile config)
        {
            _connectionString = config.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db");
            _maxBatchSize = config.GetInt("storage.sqlite.max.batch.size", 1000);
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────

        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            using var conn = OpenConnection();

            // Enable WAL mode
            ExecuteNonQuery(conn, "PRAGMA journal_mode=WAL;");
            ExecuteNonQuery(conn, "PRAGMA synchronous=NORMAL;");

            // Topics metadata table
            ExecuteNonQuery(conn, @"
                CREATE TABLE IF NOT EXISTS topics (
                    name TEXT PRIMARY KEY,
                    partition_count INTEGER NOT NULL,
                    config_json TEXT NOT NULL,
                    created_at TEXT NOT NULL
                );");

            // Consumer offsets table
            ExecuteNonQuery(conn, @"
                CREATE TABLE IF NOT EXISTS consumer_offsets (
                    consumer_group TEXT NOT NULL,
                    topic TEXT NOT NULL,
                    partition INTEGER NOT NULL,
                    committed_offset INTEGER NOT NULL,
                    PRIMARY KEY (consumer_group, topic, partition)
                );");

            // Recover existing topics from DB
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT name, partition_count, config_json, created_at FROM topics;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.GetString(0);
                var partCount = reader.GetInt32(1);
                var configJson = reader.GetString(2);
                var createdAt = DateTime.Parse(reader.GetString(3)).ToUniversalTime();
                var config = JsonSerializer.Deserialize<TopicStorageConfig>(configJson) ?? TopicStorageConfig.Default;

                _topicCache[name] = new TopicCache(name, partCount, config, createdAt);

                // Recover next offsets
                for (int p = 0; p < partCount; p++)
                {
                    var tbl = TableName(name, p);
                    EnsureMessageTable(conn, tbl);
                    long maxOffset = GetScalarLong(conn, $"SELECT MAX(offset) FROM [{tbl}];", -1);
                    _nextOffsets[(name, p)] = maxOffset + 1;
                }
            }

            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            _topicCache.Clear();
            _nextOffsets.Clear();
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

            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO topics (name, partition_count, config_json, created_at) VALUES (@n, @p, @c, @t);";
                cmd.Parameters.AddWithValue("@n", topic);
                cmd.Parameters.AddWithValue("@p", partitionCount);
                cmd.Parameters.AddWithValue("@c", JsonSerializer.Serialize(config));
                cmd.Parameters.AddWithValue("@t", now.ToString("O"));
                cmd.ExecuteNonQuery();
            }

            for (int p = 0; p < partitionCount; p++)
            {
                EnsureMessageTable(conn, TableName(topic, p), tx);
                _nextOffsets[(topic, p)] = 0;
            }

            tx.Commit();

            _topicCache[topic] = new TopicCache(topic, partitionCount, config, now);
            return Task.CompletedTask;
        }

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topicCache.TryRemove(topic, out var cache)) return Task.CompletedTask;

            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            for (int p = 0; p < cache.PartitionCount; p++)
            {
                ExecuteNonQuery(conn, $"DROP TABLE IF EXISTS [{TableName(topic, p)}];", tx);
                _nextOffsets.TryRemove((topic, p), out _);
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM topics WHERE name = @n;";
                cmd.Parameters.AddWithValue("@n", topic);
                cmd.ExecuteNonQuery();
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM consumer_offsets WHERE topic = @t;";
                cmd.Parameters.AddWithValue("@t", topic);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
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

            using var conn = OpenConnection();
            long offset = _nextOffsets.AddOrUpdate((topic, partition), 0, (_, v) => v);
            _nextOffsets[(topic, partition)] = offset + 1;
            message.Offset = offset;

            InsertMessage(conn, TableName(topic, partition), message);
            return Task.FromResult(offset);
        }

        public Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);
            if (messages.Count == 0) return Task.FromResult(-1L);

            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            var tbl = TableName(topic, partition);
            long lastOffset = -1;

            foreach (var msg in messages)
            {
                long offset = _nextOffsets.AddOrUpdate((topic, partition), 0, (_, v) => v);
                _nextOffsets[(topic, partition)] = offset + 1;
                msg.Offset = offset;
                InsertMessage(conn, tbl, msg, tx);
                lastOffset = offset;
            }

            tx.Commit();
            return Task.FromResult(lastOffset);
        }

        public Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);

            using var conn = OpenConnection();
            var tbl = TableName(topic, partition);

            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT offset, key, value, headers_json, timestamp, event_type, event_id FROM [{tbl}] WHERE offset >= @from ORDER BY offset LIMIT @max;";
            cmd.Parameters.AddWithValue("@from", fromOffset);
            cmd.Parameters.AddWithValue("@max", maxCount);

            var results = new List<StoredMessage>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                results.Add(ReadMessage(reader));

            return Task.FromResult<IReadOnlyList<StoredMessage>>(results);
        }

        public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);
            return Task.FromResult(_nextOffsets.GetValueOrDefault((topic, partition), 0) - 1);
        }

        public Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            ValidateTopicPartition(topic, partition);

            using var conn = OpenConnection();
            long earliest = GetScalarLong(conn, $"SELECT MIN(offset) FROM [{TableName(topic, partition)}];", -1);
            return Task.FromResult(earliest);
        }

        // ── Consumer group offsets ────────────────────────────────────────────

        public Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO consumer_offsets (consumer_group, topic, partition, committed_offset)
                VALUES (@g, @t, @p, @o)
                ON CONFLICT(consumer_group, topic, partition) DO UPDATE SET committed_offset = @o;";
            cmd.Parameters.AddWithValue("@g", consumerGroup);
            cmd.Parameters.AddWithValue("@t", topic);
            cmd.Parameters.AddWithValue("@p", partition);
            cmd.Parameters.AddWithValue("@o", offset);
            cmd.ExecuteNonQuery();
            return Task.CompletedTask;
        }

        public Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT committed_offset FROM consumer_offsets WHERE consumer_group = @g AND topic = @t AND partition = @p;";
            cmd.Parameters.AddWithValue("@g", consumerGroup);
            cmd.Parameters.AddWithValue("@t", topic);
            cmd.Parameters.AddWithValue("@p", partition);
            var result = cmd.ExecuteScalar();
            return Task.FromResult(result != null && result != DBNull.Value ? Convert.ToInt64(result) : -1L);
        }

        public Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT consumer_group, topic, partition, committed_offset FROM consumer_offsets WHERE consumer_group = @g;";
            cmd.Parameters.AddWithValue("@g", consumerGroup);

            var results = new List<ConsumerGroupOffsetInfo>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                results.Add(new ConsumerGroupOffsetInfo
                {
                    ConsumerGroup = reader.GetString(0),
                    Topic = reader.GetString(1),
                    Partition = reader.GetInt32(2),
                    CommittedOffset = reader.GetInt64(3)
                });
            }

            return Task.FromResult<IReadOnlyList<ConsumerGroupOffsetInfo>>(results);
        }

        // ── Retention ─────────────────────────────────────────────────────────

        public Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topicCache.TryGetValue(topic, out var cache)) return Task.CompletedTask;
            var config = cache.Config;

            if (!config.HasRetentionPolicy && !config.IsCompacted) return Task.CompletedTask;

            using var conn = OpenConnection();
            for (int p = 0; p < cache.PartitionCount; p++)
            {
                var tbl = TableName(topic, p);

                if (config.RetentionPeriod.HasValue)
                {
                    var cutoff = (DateTime.UtcNow - config.RetentionPeriod.Value).ToString("O");
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = $"DELETE FROM [{tbl}] WHERE timestamp < @cutoff;";
                    cmd.Parameters.AddWithValue("@cutoff", cutoff);
                    cmd.ExecuteNonQuery();
                }

                if (config.MaxMessageCount.HasValue)
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = $@"
                        DELETE FROM [{tbl}] WHERE offset NOT IN (
                            SELECT offset FROM [{tbl}] ORDER BY offset DESC LIMIT @maxCount
                        );";
                    cmd.Parameters.AddWithValue("@maxCount", config.MaxMessageCount.Value);
                    cmd.ExecuteNonQuery();
                }

                if (config.IsCompacted)
                {
                    // Keep only latest record per key (delete duplicates)
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = $@"
                        DELETE FROM [{tbl}] WHERE rowid NOT IN (
                            SELECT MAX(rowid) FROM [{tbl}] WHERE key IS NOT NULL GROUP BY key
                            UNION ALL
                            SELECT rowid FROM [{tbl}] WHERE key IS NULL
                        );";
                    cmd.ExecuteNonQuery();
                }
            }

            // Size-based retention: aggregate across all partitions
            if (config.MaxSizeBytes.HasValue)
            {
                long totalSize = 0;
                for (int p = 0; p < cache.PartitionCount; p++)
                {
                    var tbl = TableName(topic, p);
                    totalSize += GetScalarLong(conn, $"SELECT COALESCE(SUM(LENGTH(value)), 0) FROM [{tbl}];", 0);
                }

                if (totalSize > config.MaxSizeBytes.Value)
                {
                    // Delete oldest messages across partitions until under limit
                    for (int p = 0; p < cache.PartitionCount && totalSize > config.MaxSizeBytes.Value; p++)
                    {
                        var tbl = TableName(topic, p);
                        // Delete 10% of messages from this partition (oldest first)
                        long count = GetScalarLong(conn, $"SELECT COUNT(*) FROM [{tbl}];", 0);
                        long deleteCount = Math.Max(1, count / 10);
                        using var cmd = conn.CreateCommand();
                        cmd.CommandText = $"DELETE FROM [{tbl}] WHERE offset IN (SELECT offset FROM [{tbl}] ORDER BY offset ASC LIMIT @n);";
                        cmd.Parameters.AddWithValue("@n", deleteCount);
                        cmd.ExecuteNonQuery();

                        totalSize = 0;
                        for (int pp = 0; pp < cache.PartitionCount; pp++)
                            totalSize += GetScalarLong(conn, $"SELECT COALESCE(SUM(LENGTH(value)), 0) FROM [{TableName(topic, pp)}];", 0);
                    }
                }
            }

            return Task.CompletedTask;
        }

        // ── Internal helpers ──────────────────────────────────────────────────

        private SqliteConnection OpenConnection()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        private static string TableName(string topic, int partition)
            => $"messages_{Sanitize(topic)}_{partition}";

        private static string Sanitize(string name)
            => name.Replace('-', '_').Replace('.', '_').Replace(' ', '_');

        private void ValidateTopicPartition(string topic, int partition)
        {
            if (!_topicCache.TryGetValue(topic, out var cache))
                throw new InvalidOperationException($"Topic '{topic}' does not exist.");
            if (partition < 0 || partition >= cache.PartitionCount)
                throw new ArgumentOutOfRangeException(nameof(partition), $"Partition {partition} out of range [0..{cache.PartitionCount - 1}].");
        }

        private static void EnsureMessageTable(SqliteConnection conn, string tbl, SqliteTransaction tx = null)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $@"
                CREATE TABLE IF NOT EXISTS [{tbl}] (
                    offset INTEGER PRIMARY KEY,
                    key TEXT,
                    value BLOB,
                    headers_json TEXT,
                    timestamp TEXT NOT NULL,
                    event_type TEXT,
                    event_id TEXT
                );";
            cmd.ExecuteNonQuery();
        }

        private static void InsertMessage(SqliteConnection conn, string tbl, StoredMessage msg, SqliteTransaction tx = null)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $@"
                INSERT INTO [{tbl}] (offset, key, value, headers_json, timestamp, event_type, event_id)
                VALUES (@o, @k, @v, @h, @t, @et, @ei);";
            cmd.Parameters.AddWithValue("@o", msg.Offset);
            cmd.Parameters.AddWithValue("@k", (object)msg.Key ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@v", (object)msg.Value ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@h", msg.Headers != null && msg.Headers.Count > 0
                ? JsonSerializer.Serialize(msg.Headers)
                : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@t", msg.Timestamp.ToString("O"));
            cmd.Parameters.AddWithValue("@et", (object)msg.EventType ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ei", (object)msg.EventId ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }

        private static StoredMessage ReadMessage(SqliteDataReader reader)
        {
            string headersJson = reader.IsDBNull(3) ? null : reader.GetString(3);
            IReadOnlyDictionary<string, string> headers = null;
            if (!string.IsNullOrEmpty(headersJson))
                headers = JsonSerializer.Deserialize<Dictionary<string, string>>(headersJson);

            return new StoredMessage
            {
                Offset = reader.GetInt64(0),
                Key = reader.IsDBNull(1) ? null : reader.GetString(1),
                Value = reader.IsDBNull(2) ? null : (byte[])reader.GetValue(2),
                Headers = headers,
                Timestamp = DateTime.Parse(reader.GetString(4)).ToUniversalTime(),
                EventType = reader.IsDBNull(5) ? null : reader.GetString(5),
                EventId = reader.IsDBNull(6) ? null : reader.GetString(6)
            };
        }

        private static void ExecuteNonQuery(SqliteConnection conn, string sql, SqliteTransaction tx = null)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        private static long GetScalarLong(SqliteConnection conn, string sql, long defaultValue)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            var result = cmd.ExecuteScalar();
            return result != null && result != DBNull.Value ? Convert.ToInt64(result) : defaultValue;
        }

        private sealed record TopicCache(string TopicName, int PartitionCount, TopicStorageConfig Config, DateTime CreatedAt);
    }
}
