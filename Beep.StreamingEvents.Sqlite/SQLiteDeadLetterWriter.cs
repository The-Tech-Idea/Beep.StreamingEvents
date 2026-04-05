using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IDeadLetterWriter"/> for durable dead-letter quarantine.
    /// </summary>
    public sealed class SQLiteDeadLetterWriter : IDeadLetterWriter
    {
        private static readonly JsonSerializerOptions s_jsonOpts = new() { WriteIndented = false };

        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteDeadLetterWriter(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteDeadLetterWriter(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        public async Task WriteAsync(DeadLetterRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO dead_letters
                    (dead_letter_id, original_event_id, original_topic, dead_letter_topic,
                     consumer_group, failure_reason, failure_category, attempt_count,
                     first_failed_at, dead_lettered_at, original_payload, original_headers, status)
                VALUES
                    (@dlid, @oeid, @otopic, @dltopic,
                     @cg, @reason, @cat, @attempts,
                     @first, @dlat, @payload, @headers, @status);";
            cmd.Parameters.AddWithValue("@dlid", record.DeadLetterId);
            cmd.Parameters.AddWithValue("@oeid", (object)record.OriginalEventId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@otopic", (object)record.OriginalTopic ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@dltopic", (object)record.DeadLetterTopic ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cg", (object)record.ConsumerGroup ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@reason", (object)record.FailureReason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cat", (object)record.FailureCategory ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@attempts", record.AttemptCount);
            cmd.Parameters.AddWithValue("@first", record.FirstFailedAt.ToString("o"));
            cmd.Parameters.AddWithValue("@dlat", record.DeadLetteredAt.ToString("o"));
            cmd.Parameters.AddWithValue("@payload", (object)record.OriginalPayloadBytes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@headers", record.OriginalHeaders is not null
                ? JsonSerializer.Serialize(record.OriginalHeaders, s_jsonOpts)
                : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@status", record.Status ?? "Quarantined");
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<DeadLetterRecord>> QueryAsync(string topic, int maxRecords = 100, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT dead_letter_id, original_event_id, original_topic, dead_letter_topic,
                       consumer_group, failure_reason, failure_category, attempt_count,
                       first_failed_at, dead_lettered_at, original_payload, original_headers, status
                FROM dead_letters
                WHERE (@topic IS NULL OR original_topic = @topic)
                ORDER BY dead_lettered_at DESC
                LIMIT @limit;";
            cmd.Parameters.AddWithValue("@topic", string.IsNullOrEmpty(topic) ? (object)DBNull.Value : topic);
            cmd.Parameters.AddWithValue("@limit", maxRecords);

            var results = new List<DeadLetterRecord>();
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                results.Add(ReadRecord(reader));
            }
            return results;
        }

        public async Task ReplayAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dead_letters SET status = 'Replayed' WHERE dead_letter_id = @dlid;";
            cmd.Parameters.AddWithValue("@dlid", deadLetterId);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task DiscardAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dead_letters SET status = 'Discarded' WHERE dead_letter_id = @dlid;";
            cmd.Parameters.AddWithValue("@dlid", deadLetterId);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static DeadLetterRecord ReadRecord(SqliteDataReader reader)
        {
            Dictionary<string, string> headers = null;
            if (!reader.IsDBNull(11))
            {
                var json = reader.GetString(11);
                headers = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            }

            return new DeadLetterRecord
            {
                DeadLetterId = reader.GetString(0),
                OriginalEventId = reader.IsDBNull(1) ? null : reader.GetString(1),
                OriginalTopic = reader.IsDBNull(2) ? null : reader.GetString(2),
                DeadLetterTopic = reader.IsDBNull(3) ? null : reader.GetString(3),
                ConsumerGroup = reader.IsDBNull(4) ? null : reader.GetString(4),
                FailureReason = reader.IsDBNull(5) ? null : reader.GetString(5),
                FailureCategory = reader.IsDBNull(6) ? null : reader.GetString(6),
                AttemptCount = reader.GetInt32(7),
                FirstFailedAt = DateTime.Parse(reader.GetString(8)),
                DeadLetteredAt = DateTime.Parse(reader.GetString(9)),
                OriginalPayloadBytes = reader.IsDBNull(10) ? null : (byte[])reader[10],
                OriginalHeaders = headers,
                Status = reader.GetString(12)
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
                CREATE TABLE IF NOT EXISTS dead_letters (
                    dead_letter_id TEXT PRIMARY KEY,
                    original_event_id TEXT,
                    original_topic TEXT,
                    dead_letter_topic TEXT,
                    consumer_group TEXT,
                    failure_reason TEXT,
                    failure_category TEXT,
                    attempt_count INTEGER NOT NULL DEFAULT 0,
                    first_failed_at TEXT NOT NULL,
                    dead_lettered_at TEXT NOT NULL,
                    original_payload BLOB,
                    original_headers TEXT,
                    status TEXT NOT NULL DEFAULT 'Quarantined'
                );
                CREATE INDEX IF NOT EXISTS idx_dl_topic_status ON dead_letters (original_topic, status);
                CREATE INDEX IF NOT EXISTS idx_dl_dltopic ON dead_letters (dead_letter_topic, status);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
