using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IConsumerLagMonitor"/>.
    /// Computes lag from committed offsets stored in <c>stream_checkpoints</c> (written by
    /// <see cref="SQLiteCheckpointStore"/>) and a high-water mark table maintained via
    /// <see cref="RecordPublished"/>.
    /// </summary>
    public sealed class SQLiteConsumerLagMonitor : IConsumerLagMonitor
    {
        private readonly string _connectionString;
        private bool _initialized;

        private readonly ConcurrentDictionary<(string Topic, string Group), byte> _registered = new();
        private readonly ConcurrentDictionary<(string Topic, string Group), long> _prevLag = new();

        public SQLiteConsumerLagMonitor(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteConsumerLagMonitor(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── IConsumerLagMonitor ───────────────────────────────────────────────

        public void RegisterGroup(string topic, string consumerGroup)
            => _registered.TryAdd((topic, consumerGroup), 0);

        public void UnregisterGroup(string topic, string consumerGroup)
        {
            _registered.TryRemove((topic, consumerGroup), out _);
            _prevLag.TryRemove((topic, consumerGroup), out _);
        }

        public async Task<ConsumerGroupLagReport> GetLagAsync(
            string topic, string consumerGroup,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var snapshot = await BuildSnapshotAsync(topic, consumerGroup, cancellationToken).ConfigureAwait(false);
            return new ConsumerGroupLagReport
            {
                ConsumerGroup = consumerGroup,
                SampledAt = DateTimeOffset.UtcNow,
                Snapshots = new[] { snapshot }
            };
        }

        public async Task<IReadOnlyList<ConsumerGroupLagReport>> GetAllLagsAsync(
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            var byGroup = new Dictionary<string, List<LagSnapshot>>(StringComparer.Ordinal);
            foreach (var key in _registered.Keys)
            {
                var snap = await BuildSnapshotAsync(key.Topic, key.Group, cancellationToken).ConfigureAwait(false);
                if (!byGroup.TryGetValue(key.Group, out var list))
                {
                    list = new List<LagSnapshot>();
                    byGroup[key.Group] = list;
                }
                list.Add(snap);
            }

            var reports = new List<ConsumerGroupLagReport>(byGroup.Count);
            foreach (var kv in byGroup)
            {
                reports.Add(new ConsumerGroupLagReport
                {
                    ConsumerGroup = kv.Key,
                    SampledAt = DateTimeOffset.UtcNow,
                    Snapshots = kv.Value.AsReadOnly()
                });
            }

            return reports;
        }

        public async IAsyncEnumerable<ConsumerGroupLagReport> PollAsync(
            TimeSpan interval,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var reports = await GetAllLagsAsync(cancellationToken).ConfigureAwait(false);
                foreach (var r in reports)
                    yield return r;

                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            }
        }

        // ── Public helpers ────────────────────────────────────────────────────

        /// <summary>
        /// Records a published message for high-water mark tracking.
        /// Call this from the coordinator after a message is published.
        /// </summary>
        public async Task RecordPublishedAsync(string topic, int partition = 0,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO lag_high_watermark (topic, partition, high_watermark)
                VALUES (@t, @p, 1)
                ON CONFLICT(topic, partition) DO UPDATE SET
                    high_watermark = lag_high_watermark.high_watermark + 1;";
            cmd.Parameters.AddWithValue("@t", topic);
            cmd.Parameters.AddWithValue("@p", partition);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        // ── Internal ──────────────────────────────────────────────────────────

        private async Task<LagSnapshot> BuildSnapshotAsync(string topic, string consumerGroup,
            CancellationToken ct)
        {
            await using var conn = OpenConnection();

            // Get high watermark
            long hwm = 0;
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COALESCE(SUM(high_watermark), 0) FROM lag_high_watermark WHERE topic = @t;";
                cmd.Parameters.AddWithValue("@t", topic);
                hwm = (long)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) ?? 0L);
            }

            // Get committed offset from stream_checkpoints
            long committed = 0;
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT COALESCE(SUM(offset_value), 0) FROM stream_checkpoints
                    WHERE topic = @t AND consumer_group = @g;";
                cmd.Parameters.AddWithValue("@t", topic);
                cmd.Parameters.AddWithValue("@g", consumerGroup);
                committed = (long)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) ?? 0L);
            }

            var lag = Math.Max(0L, hwm - committed);
            var trend = LagTrend.Unknown;
            long? prevLag = null;

            if (_prevLag.TryGetValue((topic, consumerGroup), out var prev))
            {
                prevLag = prev;
                trend = lag > prev ? LagTrend.Growing
                      : lag < prev ? LagTrend.Shrinking
                      : LagTrend.Stable;
            }
            _prevLag[(topic, consumerGroup)] = lag;

            return new LagSnapshot
            {
                Topic = topic,
                Partition = 0,
                ConsumerGroup = consumerGroup,
                CommittedOffset = committed,
                HighWatermark = hwm,
                Trend = trend,
                PreviousLag = prevLag,
                SampledAt = DateTimeOffset.UtcNow
            };
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private SqliteConnection OpenConnection()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS lag_high_watermark (
                    topic          TEXT NOT NULL,
                    partition      INTEGER NOT NULL DEFAULT 0,
                    high_watermark INTEGER NOT NULL DEFAULT 0,
                    PRIMARY KEY (topic, partition)
                );
                CREATE TABLE IF NOT EXISTS stream_checkpoints (
                    topic           TEXT NOT NULL,
                    partition       INTEGER NOT NULL DEFAULT 0,
                    consumer_group  TEXT NOT NULL,
                    offset_value    INTEGER NOT NULL DEFAULT 0,
                    committed_at    TEXT,
                    PRIMARY KEY (topic, partition, consumer_group)
                );";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
