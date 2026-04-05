using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="ICheckpointStore"/> for durable consumer checkpoint persistence.
    /// Uses a single <c>stream_checkpoints</c> table with composite primary key.
    /// </summary>
    public sealed class SQLiteCheckpointStore : ICheckpointStore
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteCheckpointStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteCheckpointStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        public async Task CommitAsync(CheckpointRecord checkpoint, CancellationToken cancellationToken = default)
        {
            if (checkpoint is null) throw new ArgumentNullException(nameof(checkpoint));
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT OR REPLACE INTO stream_checkpoints
                    (topic, partition_key, consumer_group, offset_token, sequence_number, event_id, committed_at)
                VALUES
                    (@topic, @pk, @cg, @offset, @seq, @eid, @at);";
            cmd.Parameters.AddWithValue("@topic", checkpoint.Topic);
            cmd.Parameters.AddWithValue("@pk", checkpoint.PartitionKey);
            cmd.Parameters.AddWithValue("@cg", checkpoint.ConsumerGroup);
            cmd.Parameters.AddWithValue("@offset", checkpoint.OffsetToken);
            cmd.Parameters.AddWithValue("@seq", checkpoint.SequenceNumber);
            cmd.Parameters.AddWithValue("@eid", (object)checkpoint.EventId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@at", checkpoint.CommittedAt.UtcDateTime.ToString("o"));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<CheckpointRecord?> GetAsync(string topic, string partitionKey, string consumerGroup, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT offset_token, sequence_number, event_id, committed_at
                FROM stream_checkpoints
                WHERE topic = @topic AND partition_key = @pk AND consumer_group = @cg;";
            cmd.Parameters.AddWithValue("@topic", topic);
            cmd.Parameters.AddWithValue("@pk", partitionKey);
            cmd.Parameters.AddWithValue("@cg", consumerGroup);

            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;

            return new CheckpointRecord
            {
                Topic = topic,
                PartitionKey = partitionKey,
                ConsumerGroup = consumerGroup,
                OffsetToken = reader.GetString(0),
                SequenceNumber = reader.GetInt64(1),
                EventId = reader.IsDBNull(2) ? null : reader.GetString(2),
                CommittedAt = DateTimeOffset.Parse(reader.GetString(3))
            };
        }

        public async Task PruneAsync(DateTime olderThan, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM stream_checkpoints WHERE committed_at < @cutoff;";
            cmd.Parameters.AddWithValue("@cutoff", olderThan.ToUniversalTime().ToString("o"));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<CheckpointRecord>> ListAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT topic, partition_key, consumer_group, offset_token, sequence_number, event_id, committed_at
                FROM stream_checkpoints
                WHERE consumer_group = @cg;";
            cmd.Parameters.AddWithValue("@cg", consumerGroup);

            var results = new List<CheckpointRecord>();
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                results.Add(new CheckpointRecord
                {
                    Topic = reader.GetString(0),
                    PartitionKey = reader.GetString(1),
                    ConsumerGroup = reader.GetString(2),
                    OffsetToken = reader.GetString(3),
                    SequenceNumber = reader.GetInt64(4),
                    EventId = reader.IsDBNull(5) ? null : reader.GetString(5),
                    CommittedAt = DateTimeOffset.Parse(reader.GetString(6))
                });
            }
            return results;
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
                CREATE TABLE IF NOT EXISTS stream_checkpoints (
                    topic TEXT NOT NULL,
                    partition_key TEXT NOT NULL,
                    consumer_group TEXT NOT NULL,
                    offset_token TEXT NOT NULL,
                    sequence_number INTEGER NOT NULL,
                    event_id TEXT,
                    committed_at TEXT NOT NULL,
                    PRIMARY KEY (topic, partition_key, consumer_group)
                );";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
