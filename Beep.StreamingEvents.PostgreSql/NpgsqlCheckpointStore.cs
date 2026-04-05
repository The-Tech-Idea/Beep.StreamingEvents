using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="ICheckpointStore"/>.</summary>
    public sealed class NpgsqlCheckpointStore : ICheckpointStore
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlCheckpointStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlCheckpointStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task CommitAsync(CheckpointRecord checkpoint, CancellationToken ct = default)
        {
            if (checkpoint is null) throw new ArgumentNullException(nameof(checkpoint));
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO stream_checkpoints(topic,partition_key,consumer_group,offset_token,sequence_number,event_id,committed_at)
                VALUES(@topic,@pk,@cg,@offset,@seq,@eid,@at)
                ON CONFLICT(topic,partition_key,consumer_group) DO UPDATE SET
                    offset_token=EXCLUDED.offset_token,sequence_number=EXCLUDED.sequence_number,
                    event_id=EXCLUDED.event_id,committed_at=EXCLUDED.committed_at;";
            cmd.Parameters.AddWithValue("@topic", checkpoint.Topic);
            cmd.Parameters.AddWithValue("@pk", checkpoint.PartitionKey);
            cmd.Parameters.AddWithValue("@cg", checkpoint.ConsumerGroup);
            cmd.Parameters.AddWithValue("@offset", checkpoint.OffsetToken);
            cmd.Parameters.AddWithValue("@seq", checkpoint.SequenceNumber);
            cmd.Parameters.AddWithValue("@eid", (object?)checkpoint.EventId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@at", checkpoint.CommittedAt.UtcDateTime.ToString("o"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<CheckpointRecord?> GetAsync(string topic, string partitionKey, string consumerGroup, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT offset_token,sequence_number,event_id,committed_at FROM stream_checkpoints
                WHERE topic=@topic AND partition_key=@pk AND consumer_group=@cg;";
            cmd.Parameters.AddWithValue("@topic", topic); cmd.Parameters.AddWithValue("@pk", partitionKey); cmd.Parameters.AddWithValue("@cg", consumerGroup);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await r.ReadAsync(ct).ConfigureAwait(false)) return null;
            return new CheckpointRecord { Topic=topic, PartitionKey=partitionKey, ConsumerGroup=consumerGroup,
                OffsetToken=r.GetString(0), SequenceNumber=r.GetInt64(1),
                EventId=r.IsDBNull(2)?null:r.GetString(2), CommittedAt=DateTimeOffset.Parse(r.GetString(3)) };
        }

        public async Task PruneAsync(DateTime olderThan, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM stream_checkpoints WHERE committed_at<@cutoff;";
            cmd.Parameters.AddWithValue("@cutoff", olderThan.ToUniversalTime().ToString("o"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<CheckpointRecord>> ListAsync(string consumerGroup, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT topic,partition_key,consumer_group,offset_token,sequence_number,event_id,committed_at FROM stream_checkpoints WHERE consumer_group=@cg;";
            cmd.Parameters.AddWithValue("@cg", consumerGroup);
            var results = new List<CheckpointRecord>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
                results.Add(new CheckpointRecord { Topic=r.GetString(0), PartitionKey=r.GetString(1), ConsumerGroup=r.GetString(2),
                    OffsetToken=r.GetString(3), SequenceNumber=r.GetInt64(4),
                    EventId=r.IsDBNull(5)?null:r.GetString(5), CommittedAt=DateTimeOffset.Parse(r.GetString(6)) });
            return results;
        }

        private Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString); return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS stream_checkpoints (
                topic TEXT NOT NULL, partition_key TEXT NOT NULL, consumer_group TEXT NOT NULL,
                offset_token TEXT NOT NULL, sequence_number BIGINT NOT NULL,
                event_id TEXT, committed_at TEXT NOT NULL,
                PRIMARY KEY(topic,partition_key,consumer_group));";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
