using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="IDlqReprocessor"/> that reads from the shared <c>dead_letters</c> table.</summary>
    public sealed class SqlServerDlqReprocessor : IDlqReprocessor
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerDlqReprocessor(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerDlqReprocessor(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<DlqReprocessResult> ReprocessAsync(DlqReprocessRequest request, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dead_letters SET status='PendingReplay' WHERE dead_letter_topic=@topic AND status='Quarantined';";
            cmd.Parameters.AddWithValue("@topic", request.DlqTopicName);
            int updated = await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return new DlqReprocessResult { Reprocessed=updated, Skipped=0, Failed=0 };
        }

        public async IAsyncEnumerable<DlqEnvelope<object>> PeekAsync(string dlqTopic, int maxMessages = 100, [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT TOP(@max) dead_letter_id,original_event_id,original_topic,dead_letter_topic,
                consumer_group,failure_reason,original_payload,original_headers,dead_lettered_at
                FROM dead_letters WHERE dead_letter_topic=@topic ORDER BY dead_lettered_at ASC;";
            cmd.Parameters.AddWithValue("@max", maxMessages); cmd.Parameters.AddWithValue("@topic", dlqTopic);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                yield return new DlqEnvelope<object>
                {
                    OriginalEventId=r.IsDBNull(1)?string.Empty:r.GetString(1),
                    OriginalTopic=r.IsDBNull(2)?string.Empty:r.GetString(2),
                    FailureReason=r.IsDBNull(5)?string.Empty:r.GetString(5),
                    RetryCount=0, LastFailureAt=DateTimeOffset.Parse(r.GetString(8)),
                    OriginalPayload=r.IsDBNull(6)?null:(byte[])r.GetValue(6),
                    OriginalHeaders=new System.Collections.Generic.Dictionary<string,string>()
                };
            }
        }

        public async Task<int> PurgeAsync(string dlqTopic, Func<DlqEnvelope<object>, bool>? filter = null, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            if (filter is null)
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM dead_letters WHERE dead_letter_topic=@topic;";
                cmd.Parameters.AddWithValue("@topic", dlqTopic);
                return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            var toDeleteIds = new List<string>();
            await using var conn2 = OpenConnection();
            await using var qCmd = conn2.CreateCommand();
            qCmd.CommandText = @"SELECT TOP(2147483647) dead_letter_id,original_event_id,original_topic,dead_letter_topic,
                consumer_group,failure_reason,original_payload,original_headers,dead_lettered_at
                FROM dead_letters WHERE dead_letter_topic=@topic ORDER BY dead_lettered_at ASC;";
            qCmd.Parameters.AddWithValue("@topic", dlqTopic);
            await using var rr = await qCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await rr.ReadAsync(ct).ConfigureAwait(false))
            {
                var id = rr.GetString(0);
                var env = new DlqEnvelope<object>
                {
                    OriginalEventId=rr.IsDBNull(1)?string.Empty:rr.GetString(1),
                    OriginalTopic=rr.IsDBNull(2)?string.Empty:rr.GetString(2),
                    FailureReason=rr.IsDBNull(5)?string.Empty:rr.GetString(5),
                    RetryCount=0, LastFailureAt=DateTimeOffset.Parse(rr.GetString(8)),
                    OriginalPayload=rr.IsDBNull(6)?null:(byte[])rr.GetValue(6),
                    OriginalHeaders=new System.Collections.Generic.Dictionary<string,string>()
                };
                if (filter(env)) toDeleteIds.Add(id);
            }
            int count = 0;
            foreach (var id in toDeleteIds)
            {
                await using var dCmd = conn2.CreateCommand();
                dCmd.CommandText = "DELETE FROM dead_letters WHERE dead_letter_id=@id;";
                dCmd.Parameters.AddWithValue("@id", id);
                count += await dCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            return count;
        }

        public async Task<long> GetDlqDepthAsync(string dlqTopic, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM dead_letters WHERE dead_letter_topic=@topic AND status='Quarantined';";
            cmd.Parameters.AddWithValue("@topic", dlqTopic);
            return (long)(int)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            // dead_letters is created by SqlServerDeadLetterWriter; ensure it exists
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'dead_letters',N'U') IS NULL
                CREATE TABLE dead_letters (
                    dead_letter_id NVARCHAR(100) PRIMARY KEY, original_event_id NVARCHAR(200) NULL,
                    original_topic NVARCHAR(500) NULL, dead_letter_topic NVARCHAR(500) NULL,
                    consumer_group NVARCHAR(500) NULL, failure_reason NVARCHAR(MAX) NULL,
                    failure_category NVARCHAR(200) NULL, attempt_count INT NOT NULL,
                    first_failed_at NVARCHAR(50) NOT NULL, dead_lettered_at NVARCHAR(50) NOT NULL,
                    original_payload VARBINARY(MAX) NULL, original_headers NVARCHAR(MAX) NULL, status NVARCHAR(50) NOT NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
