using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IDeadLetterWriter"/>.</summary>
    public sealed class NpgsqlDeadLetterWriter : IDeadLetterWriter
    {
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlDeadLetterWriter(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlDeadLetterWriter(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task WriteAsync(DeadLetterRecord record, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(record);
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO dead_letters
                (dead_letter_id,original_event_id,original_topic,dead_letter_topic,consumer_group,
                 failure_reason,failure_category,attempt_count,first_failed_at,dead_lettered_at,
                 original_payload,original_headers,status)
                VALUES(@dlid,@oeid,@otopic,@dltopic,@cg,@reason,@cat,@attempts,@first,@dlat,@payload,@headers,@status);";
            cmd.Parameters.AddWithValue("@dlid", record.DeadLetterId);
            cmd.Parameters.AddWithValue("@oeid", (object?)record.OriginalEventId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@otopic", (object?)record.OriginalTopic ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@dltopic", (object?)record.DeadLetterTopic ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cg", (object?)record.ConsumerGroup ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@reason", (object?)record.FailureReason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cat", (object?)record.FailureCategory ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@attempts", record.AttemptCount);
            cmd.Parameters.AddWithValue("@first", record.FirstFailedAt.ToString("o"));
            cmd.Parameters.AddWithValue("@dlat", record.DeadLetteredAt.ToString("o"));
            cmd.Parameters.AddWithValue("@payload", (object?)record.OriginalPayloadBytes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@headers", record.OriginalHeaders is not null ? JsonSerializer.Serialize(record.OriginalHeaders, s_json) : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@status", record.Status ?? "Quarantined");
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<DeadLetterRecord>> QueryAsync(string topic, int maxRecords = 100, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT dead_letter_id,original_event_id,original_topic,dead_letter_topic,
                consumer_group,failure_reason,failure_category,attempt_count,first_failed_at,dead_lettered_at,
                original_payload,original_headers,status
                FROM dead_letters WHERE dead_letter_topic=@topic ORDER BY dead_lettered_at DESC LIMIT @max;";
            cmd.Parameters.AddWithValue("@topic", topic); cmd.Parameters.AddWithValue("@max", maxRecords);
            var results = new List<DeadLetterRecord>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) results.Add(ReadRecord(r));
            return results;
        }

        public async Task ReplayAsync(string deadLetterId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dead_letters SET status='PendingReplay' WHERE dead_letter_id=@id;";
            cmd.Parameters.AddWithValue("@id", deadLetterId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task DiscardAsync(string deadLetterId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM dead_letters WHERE dead_letter_id=@id;";
            cmd.Parameters.AddWithValue("@id", deadLetterId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        private static DeadLetterRecord ReadRecord(NpgsqlDataReader r) => new()
        {
            DeadLetterId=r.GetString(0), OriginalEventId=r.IsDBNull(1)?null:r.GetString(1),
            OriginalTopic=r.IsDBNull(2)?null:r.GetString(2), DeadLetterTopic=r.IsDBNull(3)?null:r.GetString(3),
            ConsumerGroup=r.IsDBNull(4)?null:r.GetString(4), FailureReason=r.IsDBNull(5)?null:r.GetString(5),
            FailureCategory=r.IsDBNull(6)?null:r.GetString(6), AttemptCount=r.GetInt32(7),
            FirstFailedAt=DateTime.Parse(r.GetString(8)), DeadLetteredAt=DateTime.Parse(r.GetString(9)),
            OriginalPayloadBytes=r.IsDBNull(10)?null:(byte[])r.GetValue(10),
            OriginalHeaders=r.IsDBNull(11)?null:JsonSerializer.Deserialize<Dictionary<string,string>>(r.GetString(11)),
            Status=r.IsDBNull(12)?null:r.GetString(12)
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
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS dead_letters(
                dead_letter_id TEXT PRIMARY KEY, original_event_id TEXT, original_topic TEXT,
                dead_letter_topic TEXT, consumer_group TEXT, failure_reason TEXT, failure_category TEXT,
                attempt_count INT NOT NULL, first_failed_at TEXT NOT NULL, dead_lettered_at TEXT NOT NULL,
                original_payload BYTEA, original_headers TEXT, status TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS IX_dl_topic ON dead_letters(dead_letter_topic,dead_lettered_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
