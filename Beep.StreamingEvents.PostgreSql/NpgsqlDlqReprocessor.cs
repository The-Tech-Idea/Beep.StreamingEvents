using System;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IDlqReprocessor"/>.</summary>
    public sealed class NpgsqlDlqReprocessor : IDlqReprocessor
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlDlqReprocessor(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlDlqReprocessor(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<DlqReprocessResult> ReprocessAsync(DlqReprocessRequest request, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dead_letters SET status='PendingReplay' WHERE dead_letter_topic=@topic AND status='Quarantined';";
            cmd.Parameters.AddWithValue("@topic", request.DlqTopicName);
            int count = await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return new DlqReprocessResult { Reprocessed=count, Skipped=0, Failed=0 };
        }

        public async IAsyncEnumerable<DlqEnvelope<object>> PeekAsync(string dlqTopic, int maxMessages = 100, [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT dead_letter_id,original_event_id,original_topic,dead_letter_topic,
                consumer_group,failure_reason,attempt_count,dead_lettered_at,original_payload
                FROM dead_letters WHERE dead_letter_topic=@topic ORDER BY dead_lettered_at DESC LIMIT @max;";
            cmd.Parameters.AddWithValue("@topic", dlqTopic); cmd.Parameters.AddWithValue("@max", maxMessages);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
                yield return new DlqEnvelope<object>
                {
                    OriginalEventId=r.IsDBNull(1)?string.Empty:r.GetString(1),
                    OriginalTopic=r.IsDBNull(2)?string.Empty:r.GetString(2),
                    FailureReason=r.IsDBNull(5)?string.Empty:r.GetString(5),
                    RetryCount=r.GetInt32(6),
                    LastFailureAt=DateTimeOffset.Parse(r.GetString(7)),
                    OriginalPayload=r.IsDBNull(8)?null:(byte[])r.GetValue(8),
                    OriginalHeaders=new Dictionary<string,string>()
                };
        }

        public async Task<int> PurgeAsync(string dlqTopic, Func<DlqEnvelope<object>, bool>? filter = null, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            if (filter != null)
            {
                var idsToDelete = new System.Collections.Generic.List<string>();
                await using var conn2 = await OpenConnectionAsync(ct).ConfigureAwait(false);
                await using var qCmd = conn2.CreateCommand();
                qCmd.CommandText = @"SELECT dead_letter_id,original_event_id,original_topic,
                    dead_letter_topic,consumer_group,failure_reason,attempt_count,dead_lettered_at,original_payload
                    FROM dead_letters WHERE dead_letter_topic=@topic ORDER BY dead_lettered_at DESC;";
                qCmd.Parameters.AddWithValue("@topic", dlqTopic);
                await using var r2 = await qCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await r2.ReadAsync(ct).ConfigureAwait(false))
                {
                    var id = r2.GetString(0);
                    var env = new DlqEnvelope<object>
                    {
                        OriginalEventId=r2.IsDBNull(1)?string.Empty:r2.GetString(1),
                        OriginalTopic=r2.IsDBNull(2)?string.Empty:r2.GetString(2),
                        FailureReason=r2.IsDBNull(5)?string.Empty:r2.GetString(5),
                        RetryCount=r2.GetInt32(6), LastFailureAt=DateTimeOffset.Parse(r2.GetString(7)),
                        OriginalPayload=r2.IsDBNull(8)?null:(byte[])r2.GetValue(8),
                        OriginalHeaders=new System.Collections.Generic.Dictionary<string,string>()
                    };
                    if (filter(env)) idsToDelete.Add(id);
                }
                int total = 0;
                foreach (var id in idsToDelete)
                {
                    await using var del2 = conn2.CreateCommand();
                    del2.CommandText = "DELETE FROM dead_letters WHERE dead_letter_id=@id;";
                    del2.Parameters.AddWithValue("@id", id); await del2.ExecuteNonQueryAsync(ct).ConfigureAwait(false); total++;
                }
                return total;
            }
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM dead_letters WHERE dead_letter_topic=@topic;";
            cmd.Parameters.AddWithValue("@topic", dlqTopic);
            return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<long> GetDlqDepthAsync(string dlqTopic, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM dead_letters WHERE dead_letter_topic=@topic;";
            cmd.Parameters.AddWithValue("@topic", dlqTopic);
            return (long)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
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
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS dead_letters(
                dead_letter_id TEXT PRIMARY KEY, original_event_id TEXT, original_topic TEXT,
                dead_letter_topic TEXT, consumer_group TEXT, failure_reason TEXT, failure_category TEXT,
                attempt_count INT NOT NULL DEFAULT 0, first_failed_at TEXT NOT NULL DEFAULT '',
                dead_lettered_at TEXT NOT NULL, original_payload BYTEA, original_headers TEXT, status TEXT NOT NULL DEFAULT 'Quarantined');
                CREATE INDEX IF NOT EXISTS IX_dl_topic ON dead_letters(dead_letter_topic,dead_lettered_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
