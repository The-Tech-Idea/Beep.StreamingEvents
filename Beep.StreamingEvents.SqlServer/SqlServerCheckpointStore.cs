using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="ICheckpointStore"/>.</summary>
    public sealed class SqlServerCheckpointStore : ICheckpointStore
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerCheckpointStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerCheckpointStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task CommitAsync(CheckpointRecord checkpoint, CancellationToken ct = default)
        {
            if (checkpoint is null) throw new ArgumentNullException(nameof(checkpoint));
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                MERGE stream_checkpoints AS t
                USING (VALUES (@topic,@pk,@cg,@offset,@seq,@eid,@at))
                      AS s(topic,partition_key,consumer_group,offset_token,sequence_number,event_id,committed_at)
                ON t.topic=s.topic AND t.partition_key=s.partition_key AND t.consumer_group=s.consumer_group
                WHEN MATCHED THEN
                    UPDATE SET offset_token=s.offset_token,sequence_number=s.sequence_number,event_id=s.event_id,committed_at=s.committed_at
                WHEN NOT MATCHED THEN
                    INSERT (topic,partition_key,consumer_group,offset_token,sequence_number,event_id,committed_at)
                    VALUES (s.topic,s.partition_key,s.consumer_group,s.offset_token,s.sequence_number,s.event_id,s.committed_at);";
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
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT offset_token,sequence_number,event_id,committed_at
                FROM stream_checkpoints WHERE topic=@topic AND partition_key=@pk AND consumer_group=@cg;";
            cmd.Parameters.AddWithValue("@topic", topic);
            cmd.Parameters.AddWithValue("@pk", partitionKey);
            cmd.Parameters.AddWithValue("@cg", consumerGroup);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await r.ReadAsync(ct).ConfigureAwait(false)) return null;
            return new CheckpointRecord { Topic=topic, PartitionKey=partitionKey, ConsumerGroup=consumerGroup,
                OffsetToken=r.GetString(0), SequenceNumber=r.GetInt64(1),
                EventId=r.IsDBNull(2)?null:r.GetString(2), CommittedAt=DateTimeOffset.Parse(r.GetString(3)) };
        }

        public async Task PruneAsync(DateTime olderThan, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM stream_checkpoints WHERE committed_at < @cutoff;";
            cmd.Parameters.AddWithValue("@cutoff", olderThan.ToUniversalTime().ToString("o"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<CheckpointRecord>> ListAsync(string consumerGroup, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT topic,partition_key,consumer_group,offset_token,sequence_number,event_id,committed_at
                FROM stream_checkpoints WHERE consumer_group=@cg;";
            cmd.Parameters.AddWithValue("@cg", consumerGroup);
            var results = new List<CheckpointRecord>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
                results.Add(new CheckpointRecord { Topic=r.GetString(0), PartitionKey=r.GetString(1), ConsumerGroup=r.GetString(2),
                    OffsetToken=r.GetString(3), SequenceNumber=r.GetInt64(4),
                    EventId=r.IsDBNull(5)?null:r.GetString(5), CommittedAt=DateTimeOffset.Parse(r.GetString(6)) });
            return results;
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'stream_checkpoints',N'U') IS NULL
                CREATE TABLE stream_checkpoints (
                    topic NVARCHAR(500) NOT NULL, partition_key NVARCHAR(500) NOT NULL,
                    consumer_group NVARCHAR(500) NOT NULL, offset_token NVARCHAR(1000) NOT NULL,
                    sequence_number BIGINT NOT NULL, event_id NVARCHAR(500) NULL,
                    committed_at NVARCHAR(50) NOT NULL,
                    CONSTRAINT PK_stream_checkpoints PRIMARY KEY (topic,partition_key,consumer_group));";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
