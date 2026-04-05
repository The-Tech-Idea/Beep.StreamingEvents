using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IDlqReprocessor"/> that reads from the <c>dead_letters</c> table
    /// (shared with <see cref="SQLiteDeadLetterWriter"/>).
    /// </summary>
    public sealed class SQLiteDlqReprocessor : IDlqReprocessor
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteDlqReprocessor(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteDlqReprocessor(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        public async Task<DlqReprocessResult> ReprocessAsync(DlqReprocessRequest request, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            var envelopes = new List<(string Id, DlqEnvelope<object> Envelope)>();
            using var conn = OpenConnection();

            // Fetch quarantined records for the requested DLQ topic
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT dead_letter_id, original_event_id, original_topic, dead_letter_topic,
                           failure_reason, attempt_count, dead_lettered_at,
                           original_payload, original_headers
                    FROM dead_letters
                    WHERE dead_letter_topic = @dltopic AND status = 'Quarantined'
                    ORDER BY dead_lettered_at ASC
                    LIMIT @limit;";
                cmd.Parameters.AddWithValue("@dltopic", request.DlqTopicName);
                cmd.Parameters.AddWithValue("@limit", request.MaxMessages);

                using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var envelope = BuildEnvelope(reader);
                    envelopes.Add((reader.GetString(0), envelope));
                }
            }

            // Apply optional filter
            var candidates = request.Filter is not null
                ? envelopes.Where(e => request.Filter(e.Envelope)).ToList()
                : envelopes;

            if (request.Mode == DlqReprocessMode.DryRun)
            {
                var dryMessages = candidates
                    .Select(e => $"Would reprocess: {e.Envelope.OriginalEventId} from {e.Envelope.OriginalTopic}")
                    .ToList();
                return new DlqReprocessResult
                {
                    Reprocessed = 0,
                    Skipped = 0,
                    Failed = 0,
                    DryRunMessages = dryMessages
                };
            }

            int reprocessed = 0;
            foreach (var (id, _) in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var upd = conn.CreateCommand();
                upd.CommandText = "UPDATE dead_letters SET status = 'Replayed' WHERE dead_letter_id = @dlid;";
                upd.Parameters.AddWithValue("@dlid", id);
                await upd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                reprocessed++;
            }

            return new DlqReprocessResult
            {
                Reprocessed = reprocessed,
                Skipped = envelopes.Count - candidates.Count,
                Failed = 0
            };
        }

        public async IAsyncEnumerable<DlqEnvelope<object>> PeekAsync(
            string dlqTopic,
            int maxMessages = 50,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT dead_letter_id, original_event_id, original_topic, dead_letter_topic,
                       failure_reason, attempt_count, dead_lettered_at,
                       original_payload, original_headers
                FROM dead_letters
                WHERE dead_letter_topic = @dltopic AND status = 'Quarantined'
                ORDER BY dead_lettered_at ASC
                LIMIT @limit;";
            cmd.Parameters.AddWithValue("@dltopic", dlqTopic);
            cmd.Parameters.AddWithValue("@limit", maxMessages);

            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return BuildEnvelope(reader);
            }
        }

        public async Task<int> PurgeAsync(string dlqTopic, Func<DlqEnvelope<object>, bool>? filter = null, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();

            if (filter is null)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM dead_letters WHERE dead_letter_topic = @dltopic AND status = 'Quarantined';";
                cmd.Parameters.AddWithValue("@dltopic", dlqTopic);
                return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            // With filter — need to read, filter, then delete by ID
            var idsToDelete = new List<string>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT dead_letter_id, original_event_id, original_topic, dead_letter_topic,
                           failure_reason, attempt_count, dead_lettered_at,
                           original_payload, original_headers
                    FROM dead_letters
                    WHERE dead_letter_topic = @dltopic AND status = 'Quarantined';";
                cmd.Parameters.AddWithValue("@dltopic", dlqTopic);

                using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var id = reader.GetString(0);
                    var envelope = BuildEnvelope(reader);
                    if (filter(envelope))
                        idsToDelete.Add(id);
                }
            }

            if (idsToDelete.Count == 0) return 0;

            using var tx = conn.BeginTransaction();
            foreach (var id in idsToDelete)
            {
                using var del = conn.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM dead_letters WHERE dead_letter_id = @dlid;";
                del.Parameters.AddWithValue("@dlid", id);
                await del.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            tx.Commit();
            return idsToDelete.Count;
        }

        public async Task<long> GetDlqDepthAsync(string dlqTopic, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM dead_letters WHERE dead_letter_topic = @dltopic AND status = 'Quarantined';";
            cmd.Parameters.AddWithValue("@dltopic", dlqTopic);
            var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return (long)result;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static DlqEnvelope<object> BuildEnvelope(SqliteDataReader reader)
        {
            object payload = null;
            if (!reader.IsDBNull(7))
            {
                var bytes = (byte[])reader[7];
                try { payload = JsonSerializer.Deserialize<object>(bytes); }
                catch { payload = bytes; }
            }

            Dictionary<string, string> headers = null;
            if (!reader.IsDBNull(8))
            {
                try { headers = JsonSerializer.Deserialize<Dictionary<string, string>>(reader.GetString(8)); }
                catch { headers = new Dictionary<string, string>(); }
            }

            return new DlqEnvelope<object>
            {
                OriginalEventId = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                OriginalTopic = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                FailureReason = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                RetryCount = reader.GetInt32(5),
                LastFailureAt = DateTimeOffset.Parse(reader.GetString(6)),
                OriginalPayload = payload,
                OriginalHeaders = headers ?? new Dictionary<string, string>()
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
            // The dead_letters table is created by SQLiteDeadLetterWriter.
            // Create it here too (IF NOT EXISTS) so the reprocessor can work independently.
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
                );";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
