using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IOutboxStore"/> for durable transactional outbox pattern.
    /// </summary>
    public sealed class SQLiteOutboxStore : IOutboxStore
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteOutboxStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteOutboxStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        public async Task InsertAsync(OutboxRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO outbox_messages
                    (outbox_id, idempotency_key, topic, event_type, event_id,
                     payload, content_type, partition_key, correlation_id,
                     created_at, dispatched_at, failed_at, attempt_count, status, failure_reason)
                VALUES
                    (@oid, @ik, @topic, @et, @eid,
                     @payload, @ct, @pk, @cid,
                     @created, @dispatched, @failed, @attempts, @status, @reason);";
            cmd.Parameters.AddWithValue("@oid", record.OutboxId);
            cmd.Parameters.AddWithValue("@ik", (object)record.IdempotencyKey ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@topic", (object)record.Topic ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@et", (object)record.EventType ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@eid", (object)record.EventId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@payload", (object)record.PayloadBytes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ct", record.ContentType ?? "application/json");
            cmd.Parameters.AddWithValue("@pk", (object)record.PartitionKey ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cid", (object)record.CorrelationId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@created", record.CreatedAt.ToString("o"));
            cmd.Parameters.AddWithValue("@dispatched", record.DispatchedAt.HasValue ? record.DispatchedAt.Value.ToString("o") : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@failed", record.FailedAt.HasValue ? record.FailedAt.Value.ToString("o") : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@attempts", record.AttemptCount);
            cmd.Parameters.AddWithValue("@status", record.Status ?? "Pending");
            cmd.Parameters.AddWithValue("@reason", (object)record.FailureReason ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT outbox_id, idempotency_key, topic, event_type, event_id,
                       payload, content_type, partition_key, correlation_id,
                       created_at, dispatched_at, failed_at, attempt_count, status, failure_reason
                FROM outbox_messages
                WHERE status = 'Pending'
                ORDER BY created_at ASC
                LIMIT @limit;";
            cmd.Parameters.AddWithValue("@limit", batchSize);

            var results = new List<OutboxRecord>();
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                results.Add(ReadOutboxRecord(reader));
            }
            return results;
        }

        public async Task MarkDispatchedAsync(string outboxId, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE outbox_messages
                SET status = 'Dispatched', dispatched_at = @now
                WHERE outbox_id = @oid;";
            cmd.Parameters.AddWithValue("@oid", outboxId);
            cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task MarkFailedAsync(string outboxId, string reason, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE outbox_messages
                SET status = 'Failed', failed_at = @now, failure_reason = @reason, attempt_count = attempt_count + 1
                WHERE outbox_id = @oid;";
            cmd.Parameters.AddWithValue("@oid", outboxId);
            cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
            cmd.Parameters.AddWithValue("@reason", (object)reason ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task AbandonStaleAsync(TimeSpan maxAge, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            var cutoff = (DateTime.UtcNow - maxAge).ToString("o");
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE outbox_messages
                SET status = 'Abandoned'
                WHERE status = 'Pending' AND created_at < @cutoff;";
            cmd.Parameters.AddWithValue("@cutoff", cutoff);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static OutboxRecord ReadOutboxRecord(SqliteDataReader reader)
        {
            return new OutboxRecord
            {
                OutboxId = reader.GetString(0),
                IdempotencyKey = reader.IsDBNull(1) ? null : reader.GetString(1),
                Topic = reader.IsDBNull(2) ? null : reader.GetString(2),
                EventType = reader.IsDBNull(3) ? null : reader.GetString(3),
                EventId = reader.IsDBNull(4) ? null : reader.GetString(4),
                PayloadBytes = reader.IsDBNull(5) ? null : (byte[])reader[5],
                ContentType = reader.IsDBNull(6) ? "application/json" : reader.GetString(6),
                PartitionKey = reader.IsDBNull(7) ? null : reader.GetString(7),
                CorrelationId = reader.IsDBNull(8) ? null : reader.GetString(8),
                CreatedAt = DateTime.Parse(reader.GetString(9)),
                DispatchedAt = reader.IsDBNull(10) ? null : DateTime.Parse(reader.GetString(10)),
                FailedAt = reader.IsDBNull(11) ? null : DateTime.Parse(reader.GetString(11)),
                AttemptCount = reader.GetInt32(12),
                Status = reader.GetString(13),
                FailureReason = reader.IsDBNull(14) ? null : reader.GetString(14)
            };
        }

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
                CREATE TABLE IF NOT EXISTS outbox_messages (
                    outbox_id TEXT PRIMARY KEY,
                    idempotency_key TEXT,
                    topic TEXT,
                    event_type TEXT,
                    event_id TEXT,
                    payload BLOB,
                    content_type TEXT NOT NULL DEFAULT 'application/json',
                    partition_key TEXT,
                    correlation_id TEXT,
                    created_at TEXT NOT NULL,
                    dispatched_at TEXT,
                    failed_at TEXT,
                    attempt_count INTEGER NOT NULL DEFAULT 0,
                    status TEXT NOT NULL DEFAULT 'Pending',
                    failure_reason TEXT
                );
                CREATE INDEX IF NOT EXISTS idx_outbox_status_created ON outbox_messages (status, created_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
