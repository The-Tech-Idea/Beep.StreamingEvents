using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IOffsetSeeker"/> for consumer offset management.
    /// Stores per-topic/partition offsets and partition bounds in SQLite tables,
    /// enabling durable seek operations across process restarts.
    /// </summary>
    public sealed class SQLiteOffsetSeeker : IOffsetSeeker
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteOffsetSeeker(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteOffsetSeeker(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── IOffsetSeeker ─────────────────────────────────────────────────────

        public async Task SeekAsync(SeekRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            foreach (var partition in request.Partitions)
            {
                long targetOffset = request.Target switch
                {
                    OffsetResetTarget.Earliest => await GetMinOffsetAsync(conn, request.Topic, partition, cancellationToken).ConfigureAwait(false),
                    OffsetResetTarget.Latest => await GetMaxOffsetAsync(conn, request.Topic, partition, cancellationToken).ConfigureAwait(false),
                    OffsetResetTarget.SpecificOffset => request.SpecificOffset ?? 0,
                    OffsetResetTarget.Timestamp => 0,
                    _ => 0
                };

                await UpsertOffsetAsync(conn, request.Topic, request.ConsumerGroup, partition, targetOffset, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task<IReadOnlyList<SeekResult>> SeekToTimestampAsync(
            SeekToTimestampRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            var results = new List<SeekResult>();
            using var conn = OpenConnection();
            foreach (var partition in request.Partitions)
            {
                var previous = await GetOffsetAsync(conn, request.Topic, request.ConsumerGroup, partition, cancellationToken).ConfigureAwait(false);
                var target = await GetMinOffsetAsync(conn, request.Topic, partition, cancellationToken).ConfigureAwait(false);
                await UpsertOffsetAsync(conn, request.Topic, request.ConsumerGroup, partition, target, cancellationToken).ConfigureAwait(false);

                results.Add(new SeekResult(request.Topic, partition, target, previous, true));
            }

            return results;
        }

        public async Task SeekToBeginningAsync(
            string topic, IReadOnlyList<int> partitions, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            foreach (var partition in partitions)
            {
                var min = await GetMinOffsetAsync(conn, topic, partition, cancellationToken).ConfigureAwait(false);
                await UpsertOffsetAsync(conn, topic, string.Empty, partition, min, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task<IReadOnlyList<SeekResult>> SeekToEndAsync(
            string topic, IReadOnlyList<int> partitions, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            var results = new List<SeekResult>();
            using var conn = OpenConnection();
            foreach (var partition in partitions)
            {
                var previous = await GetOffsetAsync(conn, topic, string.Empty, partition, cancellationToken).ConfigureAwait(false);
                var max = await GetMaxOffsetAsync(conn, topic, partition, cancellationToken).ConfigureAwait(false);
                await UpsertOffsetAsync(conn, topic, string.Empty, partition, max, cancellationToken).ConfigureAwait(false);

                results.Add(new SeekResult(topic, partition, max, previous, true));
            }

            return results;
        }

        // ── Setup helper ──────────────────────────────────────────────────────

        /// <summary>
        /// Registers known partition bounds. Call before SeekToBeginning/SeekToEnd.
        /// </summary>
        public async Task SetPartitionBoundsAsync(string topic, int partition, long minOffset, long maxOffset, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT OR REPLACE INTO offset_seeker_bounds (topic, partition_id, min_offset, max_offset)
                VALUES (@topic, @part, @min, @max);";
            cmd.Parameters.AddWithValue("@topic", topic);
            cmd.Parameters.AddWithValue("@part", partition);
            cmd.Parameters.AddWithValue("@min", minOffset);
            cmd.Parameters.AddWithValue("@max", maxOffset);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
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
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS offset_seeker (
                    topic          TEXT    NOT NULL,
                    consumer_group TEXT    NOT NULL,
                    partition_id   INTEGER NOT NULL,
                    current_offset INTEGER NOT NULL DEFAULT 0,
                    PRIMARY KEY (topic, consumer_group, partition_id)
                );
                CREATE TABLE IF NOT EXISTS offset_seeker_bounds (
                    topic        TEXT    NOT NULL,
                    partition_id INTEGER NOT NULL,
                    min_offset   INTEGER NOT NULL DEFAULT 0,
                    max_offset   INTEGER NOT NULL DEFAULT 0,
                    PRIMARY KEY (topic, partition_id)
                );";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }

        private static async Task UpsertOffsetAsync(
            SqliteConnection conn, string topic, string consumerGroup, int partition, long offset, CancellationToken ct)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT OR REPLACE INTO offset_seeker (topic, consumer_group, partition_id, current_offset)
                VALUES (@topic, @cg, @part, @off);";
            cmd.Parameters.AddWithValue("@topic", topic);
            cmd.Parameters.AddWithValue("@cg", consumerGroup ?? string.Empty);
            cmd.Parameters.AddWithValue("@part", partition);
            cmd.Parameters.AddWithValue("@off", offset);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        private static async Task<long> GetOffsetAsync(
            SqliteConnection conn, string topic, string consumerGroup, int partition, CancellationToken ct)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT current_offset FROM offset_seeker WHERE topic = @topic AND consumer_group = @cg AND partition_id = @part;";
            cmd.Parameters.AddWithValue("@topic", topic);
            cmd.Parameters.AddWithValue("@cg", consumerGroup ?? string.Empty);
            cmd.Parameters.AddWithValue("@part", partition);
            var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return result != null && result != DBNull.Value ? (long)result : 0;
        }

        private static async Task<long> GetMinOffsetAsync(SqliteConnection conn, string topic, int partition, CancellationToken ct)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT min_offset FROM offset_seeker_bounds WHERE topic = @topic AND partition_id = @part;";
            cmd.Parameters.AddWithValue("@topic", topic);
            cmd.Parameters.AddWithValue("@part", partition);
            var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return result != null && result != DBNull.Value ? (long)result : 0;
        }

        private static async Task<long> GetMaxOffsetAsync(SqliteConnection conn, string topic, int partition, CancellationToken ct)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT max_offset FROM offset_seeker_bounds WHERE topic = @topic AND partition_id = @part;";
            cmd.Parameters.AddWithValue("@topic", topic);
            cmd.Parameters.AddWithValue("@part", partition);
            var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return result != null && result != DBNull.Value ? (long)result : 0;
        }
    }
}
