using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IEventStore"/> with optimistic concurrency.</summary>
    public sealed class NpgsqlEventStore : IEventStore
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlEventStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlEventStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<long> AppendAsync(string streamId, IEnumerable<EventStoreRecord> events,
            long expectedVersion = ExpectedVersion.Any, CancellationToken ct = default)
        {
            var eventList = events as IList<EventStoreRecord> ?? events.ToList();
            if (eventList.Count == 0) throw new ArgumentException("At least one event required.", nameof(events));
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct).ConfigureAwait(false);
            try
            {
                long currentVersion;
                await using (var q = conn.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = "SELECT COALESCE(MAX(version),0) FROM event_store WHERE stream_id=@sid FOR UPDATE;";
                    q.Parameters.AddWithValue("@sid", streamId);
                    currentVersion = (long)(await q.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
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
                    await using var cmd = conn.CreateCommand(); cmd.Transaction = tx;
                    cmd.CommandText = @"INSERT INTO event_store(stream_id,version,event_type,payload_bytes,content_type,occurred_at,correlation_id,causation_id,metadata_json)
                        VALUES(@sid,@v,@et,@payload,@ctype,@at,@corr,@caus,@meta);"
                        ;
                    cmd.Parameters.AddWithValue("@sid", streamId); cmd.Parameters.AddWithValue("@et", record.EventType ?? string.Empty);
                    cmd.Parameters.AddWithValue("@v", nextVersion++);
                    cmd.Parameters.AddWithValue("@payload", record.PayloadBytes.IsEmpty ? (object)DBNull.Value : record.PayloadBytes.ToArray());
                    cmd.Parameters.AddWithValue("@ctype", record.ContentType ?? "application/json");
                    cmd.Parameters.AddWithValue("@at", record.OccurredAt.ToString("o"));
                    cmd.Parameters.AddWithValue("@corr", (object?)record.CorrelationId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@caus", (object?)record.CausationId ?? DBNull.Value);
                    var metaJson = record.Metadata is { Count: > 0 } ? JsonSerializer.Serialize(record.Metadata) : null;
                    cmd.Parameters.AddWithValue("@meta", (object?)metaJson ?? DBNull.Value);
                    await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                await tx.CommitAsync(ct).ConfigureAwait(false);
                return nextVersion - 1;
            }
            catch { await tx.RollbackAsync(ct).ConfigureAwait(false); throw; }
        }

        public async Task<EventStoreSlice> LoadAsync(string streamId, long fromVersion = 1, int maxCount = int.MaxValue, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT stream_id,version,event_type,payload_bytes,content_type,occurred_at,correlation_id,causation_id,metadata_json
                FROM event_store WHERE stream_id=@sid AND version>=@from ORDER BY version ASC LIMIT @max;";
            cmd.Parameters.AddWithValue("@sid", streamId); cmd.Parameters.AddWithValue("@from", fromVersion); cmd.Parameters.AddWithValue("@max", maxCount);
            return await ReadSliceAsync(streamId, cmd, false, ct).ConfigureAwait(false);
        }

        public async Task<EventStoreSlice> LoadBackwardsAsync(string streamId, long fromVersion = long.MaxValue, int maxCount = int.MaxValue, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT stream_id,version,event_type,payload_bytes,content_type,occurred_at,correlation_id,causation_id,metadata_json
                FROM event_store WHERE stream_id=@sid AND version<=@from ORDER BY version DESC LIMIT @max;";
            cmd.Parameters.AddWithValue("@sid", streamId); cmd.Parameters.AddWithValue("@from", fromVersion); cmd.Parameters.AddWithValue("@max", maxCount);
            return await ReadSliceAsync(streamId, cmd, true, ct).ConfigureAwait(false);
        }

        public async Task DeleteStreamAsync(string streamId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM event_store WHERE stream_id=@sid;";
            cmd.Parameters.AddWithValue("@sid", streamId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<bool> StreamExistsAsync(string streamId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM event_store WHERE stream_id=@sid LIMIT 1;";
            cmd.Parameters.AddWithValue("@sid", streamId);
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
        }

        private static async Task<EventStoreSlice> ReadSliceAsync(string streamId, NpgsqlCommand cmd, bool backwards, CancellationToken ct)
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

        private Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString); return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS event_store(
                stream_id TEXT NOT NULL, version BIGINT NOT NULL, event_type TEXT NOT NULL,
                payload_bytes BYTEA, content_type TEXT NOT NULL DEFAULT 'application/json',
                occurred_at TEXT NOT NULL, correlation_id TEXT, causation_id TEXT, metadata_json TEXT,
                PRIMARY KEY(stream_id,version));
                CREATE INDEX IF NOT EXISTS IX_event_store_stream ON event_store(stream_id,version)";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
