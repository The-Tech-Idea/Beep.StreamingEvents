using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IOutboxStore"/>.</summary>
    public sealed class NpgsqlOutboxStore : IOutboxStore
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlOutboxStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlOutboxStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task InsertAsync(OutboxRecord record, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(record);
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO outbox_messages
                (outbox_id,idempotency_key,topic,event_type,event_id,payload,content_type,partition_key,correlation_id,
                 created_at,dispatched_at,failed_at,attempt_count,status,failure_reason)
                VALUES(@oid,@ik,@topic,@et,@eid,@payload,@ct2,@pk,@cid,@created,@dis,@failed,@att,@status,@reason);";
            cmd.Parameters.AddWithValue("@oid", record.OutboxId);
            cmd.Parameters.AddWithValue("@ik", (object?)record.IdempotencyKey ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@topic", (object?)record.Topic ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@et", (object?)record.EventType ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@eid", (object?)record.EventId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@payload", (object?)record.PayloadBytes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ct2", record.ContentType ?? "application/json");
            cmd.Parameters.AddWithValue("@pk", (object?)record.PartitionKey ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cid", (object?)record.CorrelationId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@created", record.CreatedAt.ToString("o"));
            cmd.Parameters.AddWithValue("@dis", record.DispatchedAt.HasValue ? record.DispatchedAt.Value.ToString("o") : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@failed", record.FailedAt.HasValue ? record.FailedAt.Value.ToString("o") : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@att", record.AttemptCount);
            cmd.Parameters.AddWithValue("@status", record.Status ?? "Pending");
            cmd.Parameters.AddWithValue("@reason", (object?)record.FailureReason ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT outbox_id,idempotency_key,topic,event_type,event_id,payload,content_type,
                partition_key,correlation_id,created_at,dispatched_at,failed_at,attempt_count,status,failure_reason
                FROM outbox_messages WHERE status='Pending' ORDER BY created_at ASC LIMIT @batch;";
            cmd.Parameters.AddWithValue("@batch", batchSize);
            var results = new List<OutboxRecord>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) results.Add(ReadRecord(r));
            return results;
        }

        public async Task MarkDispatchedAsync(string outboxId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE outbox_messages SET status='Dispatched',dispatched_at=@at WHERE outbox_id=@id;";
            cmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("o")); cmd.Parameters.AddWithValue("@id", outboxId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task MarkFailedAsync(string outboxId, string reason, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE outbox_messages SET status='Failed',failed_at=@at,failure_reason=@reason,attempt_count=attempt_count+1 WHERE outbox_id=@id;";
            cmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("o"));
            cmd.Parameters.AddWithValue("@reason", reason ?? string.Empty); cmd.Parameters.AddWithValue("@id", outboxId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task AbandonStaleAsync(TimeSpan olderThan, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE outbox_messages SET status='Abandoned' WHERE status='Pending' AND created_at<@cutoff;";
            cmd.Parameters.AddWithValue("@cutoff", DateTimeOffset.UtcNow.Subtract(olderThan).ToString("o"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        private static OutboxRecord ReadRecord(NpgsqlDataReader r) => new()
        {
            OutboxId=r.GetString(0), IdempotencyKey=r.IsDBNull(1)?null:r.GetString(1),
            Topic=r.IsDBNull(2)?null:r.GetString(2), EventType=r.IsDBNull(3)?null:r.GetString(3),
            EventId=r.IsDBNull(4)?null:r.GetString(4), PayloadBytes=r.IsDBNull(5)?null:(byte[])r.GetValue(5),
            ContentType=r.GetString(6), PartitionKey=r.IsDBNull(7)?null:r.GetString(7),
            CorrelationId=r.IsDBNull(8)?null:r.GetString(8), CreatedAt=DateTime.Parse(r.GetString(9)),
            DispatchedAt=r.IsDBNull(10)?null:DateTime.Parse(r.GetString(10)),
            FailedAt=r.IsDBNull(11)?null:DateTime.Parse(r.GetString(11)),
            AttemptCount=r.GetInt32(12), Status=r.GetString(13),
            FailureReason=r.IsDBNull(14)?null:r.GetString(14)
        };

        private Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString); return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS outbox_messages(
                outbox_id TEXT PRIMARY KEY, idempotency_key TEXT, topic TEXT, event_type TEXT, event_id TEXT,
                payload BYTEA, content_type TEXT NOT NULL, partition_key TEXT, correlation_id TEXT,
                created_at TEXT NOT NULL, dispatched_at TEXT, failed_at TEXT, attempt_count INT NOT NULL,
                status TEXT NOT NULL, failure_reason TEXT);
                CREATE INDEX IF NOT EXISTS IX_outbox_status ON outbox_messages(status,created_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
