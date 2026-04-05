using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="IEventStore"/> with optimistic concurrency.</summary>
    public sealed class SqlServerEventStore : IEventStore
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerEventStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerEventStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<long> AppendAsync(string streamId, IEnumerable<EventStoreRecord> events,
            long expectedVersion = ExpectedVersion.Any, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            var eventList = events as IList<EventStoreRecord> ?? events.ToList();
            if (eventList.Count == 0) throw new ArgumentException("At least one event required.", nameof(events));
            await EnsureTableAsync(ct).ConfigureAwait(false);

            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction(System.Data.IsolationLevel.Serializable);
            try
            {
                long currentVersion;
                await using (var qCmd = conn.CreateCommand())
                {
                    qCmd.Transaction = tx;
                    qCmd.CommandText = "SELECT ISNULL(MAX(version),0) FROM event_store WHERE stream_id=@sid;";
                    qCmd.Parameters.AddWithValue("@sid", streamId);
                    currentVersion = (long)(await qCmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
                }

                long effectiveCurrent = currentVersion == 0 ? ExpectedVersion.NoStream : currentVersion;
                if (expectedVersion != ExpectedVersion.Any)
                {
                    if (expectedVersion == ExpectedVersion.NoStream && effectiveCurrent != ExpectedVersion.NoStream)
                        throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);
                    if (expectedVersion >= 0 && effectiveCurrent != expectedVersion)
                        throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);
                }

                long nextVersion = currentVersion + 1;
                foreach (var record in eventList)
                {
                    await using var iCmd = conn.CreateCommand();
                    iCmd.Transaction = tx;
                    iCmd.CommandText = @"INSERT INTO event_store
                        (stream_id,version,event_type,payload_bytes,content_type,occurred_at,correlation_id,causation_id,metadata_json)
                        VALUES(@sid,@v,@et,@payload,@ctype,@at,@corr,@caus,@meta);";
                    iCmd.Parameters.AddWithValue("@sid", streamId);
                    iCmd.Parameters.AddWithValue("@v", nextVersion++);
                    iCmd.Parameters.AddWithValue("@et", record.EventType ?? string.Empty);
                    iCmd.Parameters.AddWithValue("@payload", record.PayloadBytes.IsEmpty ? (object)DBNull.Value : record.PayloadBytes.ToArray());
                    iCmd.Parameters.AddWithValue("@ctype", record.ContentType ?? "application/json");
                    iCmd.Parameters.AddWithValue("@at", record.OccurredAt.ToString("o"));
                    iCmd.Parameters.AddWithValue("@corr", (object?)record.CorrelationId ?? DBNull.Value);
                    iCmd.Parameters.AddWithValue("@caus", (object?)record.CausationId ?? DBNull.Value);
                    var metaJson = record.Metadata is { Count: > 0 } ? JsonSerializer.Serialize(record.Metadata) : null;
                    iCmd.Parameters.AddWithValue("@meta", (object?)metaJson ?? DBNull.Value);
                    await iCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                tx.Commit();
                return nextVersion - 1;
            }
            catch { tx.Rollback(); throw; }
        }

        public async Task<EventStoreSlice> LoadAsync(string streamId, long fromVersion = 1, int maxCount = int.MaxValue, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT TOP(@max) stream_id,version,event_type,payload_bytes,content_type,occurred_at,correlation_id,causation_id,metadata_json
                FROM event_store WHERE stream_id=@sid AND version>=@from ORDER BY version ASC;";
            cmd.Parameters.AddWithValue("@max", maxCount); cmd.Parameters.AddWithValue("@sid", streamId); cmd.Parameters.AddWithValue("@from", fromVersion);
            return await ReadSliceAsync(streamId, cmd, false, ct).ConfigureAwait(false);
        }

        public async Task<EventStoreSlice> LoadBackwardsAsync(string streamId, long fromVersion = long.MaxValue, int maxCount = int.MaxValue, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT TOP(@max) stream_id,version,event_type,payload_bytes,content_type,occurred_at,correlation_id,causation_id,metadata_json
                FROM event_store WHERE stream_id=@sid AND version<=@from ORDER BY version DESC;";
            cmd.Parameters.AddWithValue("@max", maxCount); cmd.Parameters.AddWithValue("@sid", streamId); cmd.Parameters.AddWithValue("@from", fromVersion);
            return await ReadSliceAsync(streamId, cmd, true, ct).ConfigureAwait(false);
        }

        public async Task DeleteStreamAsync(string streamId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM event_store WHERE stream_id=@sid;";
            cmd.Parameters.AddWithValue("@sid", streamId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<bool> StreamExistsAsync(string streamId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM event_store WHERE stream_id=@sid;";
            cmd.Parameters.AddWithValue("@sid", streamId);
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
        }

        private static async Task<EventStoreSlice> ReadSliceAsync(string streamId, SqlCommand cmd, bool backwards, CancellationToken ct)
        {
            var records = new List<EventStoreRecord>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var meta8 = r.IsDBNull(8) ? null : JsonSerializer.Deserialize<Dictionary<string,string>>(r.GetString(8));
                records.Add(new EventStoreRecord {
                    StreamId=r.GetString(0), Version=r.GetInt64(1), EventType=r.GetString(2),
                    PayloadBytes=r.IsDBNull(3)?default:(byte[])r.GetValue(3),
                    ContentType=r.IsDBNull(4)?"application/json":r.GetString(4),
                    OccurredAt=DateTimeOffset.Parse(r.GetString(5)),
                    CorrelationId=r.IsDBNull(6)?null:r.GetString(6),
                    CausationId=r.IsDBNull(7)?null:r.GetString(7),
                    Metadata=meta8??new Dictionary<string,string>() });
            }
            long lastVersion = records.Count > 0 ? (backwards ? records[0].Version : records[^1].Version) : 0;
            return new EventStoreSlice { Events=records, LastVersion=lastVersion, IsEndOfStream=true };
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'event_store',N'U') IS NULL
                CREATE TABLE event_store (
                    stream_id NVARCHAR(500) NOT NULL, version BIGINT NOT NULL,
                    event_type NVARCHAR(500) NOT NULL, payload_bytes VARBINARY(MAX) NULL,
                    content_type NVARCHAR(200) NOT NULL DEFAULT 'application/json',
                    occurred_at NVARCHAR(50) NOT NULL, correlation_id NVARCHAR(200) NULL,
                    causation_id NVARCHAR(200) NULL, metadata_json NVARCHAR(MAX) NULL,
                    CONSTRAINT PK_event_store PRIMARY KEY(stream_id,version));
                IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_event_store_stream')
                    CREATE INDEX IX_event_store_stream ON event_store(stream_id,version);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
