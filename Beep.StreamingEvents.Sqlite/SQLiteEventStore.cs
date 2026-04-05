using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IEventStore"/> for durable event sourcing.
    /// Uses a single <c>event_store</c> table with per-stream optimistic concurrency.
    /// </summary>
    public sealed class SQLiteEventStore : IEventStore
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteEventStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteEventStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── IEventStore ───────────────────────────────────────────────────────

        public async Task<long> AppendAsync(
            string streamId,
            IEnumerable<EventStoreRecord> events,
            long expectedVersion = ExpectedVersion.Any,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            ArgumentNullException.ThrowIfNull(events);

            var eventList = events as IList<EventStoreRecord> ?? events.ToList();
            if (eventList.Count == 0) throw new ArgumentException("At least one event must be supplied.", nameof(events));

            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            try
            {
                // Get current max version for the stream
                long currentVersion;
                using (var qCmd = conn.CreateCommand())
                {
                    qCmd.Transaction = tx;
                    qCmd.CommandText = "SELECT COALESCE(MAX(version), 0) FROM event_store WHERE stream_id = @sid;";
                    qCmd.Parameters.AddWithValue("@sid", streamId);
                    currentVersion = (long)(await qCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
                }

                long effectiveCurrent = currentVersion == 0 ? ExpectedVersion.NoStream : currentVersion;

                // Optimistic concurrency check
                if (expectedVersion != ExpectedVersion.Any)
                {
                    if (expectedVersion == ExpectedVersion.NoStream && effectiveCurrent != ExpectedVersion.NoStream)
                        throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);

                    if (expectedVersion == ExpectedVersion.EmptyStream && effectiveCurrent != 0 && effectiveCurrent != ExpectedVersion.NoStream)
                        throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);

                    if (expectedVersion >= 0 && effectiveCurrent != expectedVersion)
                        throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);
                }

                // Append events
                long nextVersion = currentVersion + 1;
                foreach (var record in eventList)
                {
                    using var iCmd = conn.CreateCommand();
                    iCmd.Transaction = tx;
                    iCmd.CommandText = @"
                        INSERT INTO event_store
                            (stream_id, version, event_type, payload_bytes, content_type, occurred_at,
                             correlation_id, causation_id, metadata_json)
                        VALUES
                            (@sid, @ver, @etype, @payload, @ctype, @occ, @corr, @caus, @meta);";
                    iCmd.Parameters.AddWithValue("@sid", streamId);
                    iCmd.Parameters.AddWithValue("@ver", nextVersion);
                    iCmd.Parameters.AddWithValue("@etype", record.EventType ?? string.Empty);
                    iCmd.Parameters.AddWithValue("@payload", record.PayloadBytes.ToArray());
                    iCmd.Parameters.AddWithValue("@ctype", record.ContentType ?? "application/json");
                    iCmd.Parameters.AddWithValue("@occ", record.OccurredAt.UtcDateTime.ToString("o"));
                    iCmd.Parameters.AddWithValue("@corr", (object?)record.CorrelationId ?? DBNull.Value);
                    iCmd.Parameters.AddWithValue("@caus", (object?)record.CausationId ?? DBNull.Value);

                    var metaJson = record.Metadata is { Count: > 0 }
                        ? JsonSerializer.Serialize(record.Metadata)
                        : null;
                    iCmd.Parameters.AddWithValue("@meta", (object?)metaJson ?? DBNull.Value);

                    await iCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    nextVersion++;
                }

                tx.Commit();
                return nextVersion - 1;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public async Task<EventStoreSlice> LoadAsync(
            string streamId,
            long fromVersion = 1,
            int maxCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            if (!await StreamExistsAsync(streamId, cancellationToken).ConfigureAwait(false))
                throw new StreamNotFoundException(streamId);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT stream_id, version, event_type, payload_bytes, content_type, occurred_at,
                       correlation_id, causation_id, metadata_json
                FROM event_store
                WHERE stream_id = @sid AND version >= @from
                ORDER BY version ASC
                LIMIT @limit;";
            cmd.Parameters.AddWithValue("@sid", streamId);
            cmd.Parameters.AddWithValue("@from", fromVersion);
            cmd.Parameters.AddWithValue("@limit", maxCount);

            var events = new List<EventStoreRecord>();
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                events.Add(ReadRecord(reader));
            }

            // Get total max version for end-of-stream check
            long maxVersion;
            using (var maxCmd = conn.CreateCommand())
            {
                maxCmd.CommandText = "SELECT COALESCE(MAX(version), 0) FROM event_store WHERE stream_id = @sid;";
                maxCmd.Parameters.AddWithValue("@sid", streamId);
                maxVersion = (long)(await maxCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
            }

            var lastVersion = events.Count > 0 ? events[^1].Version : maxVersion;
            var isEnd = events.Count == 0 || events[^1].Version == maxVersion;

            return new EventStoreSlice
            {
                Events = events.AsReadOnly(),
                LastVersion = lastVersion,
                IsEndOfStream = isEnd
            };
        }

        public async Task<EventStoreSlice> LoadBackwardsAsync(
            string streamId,
            long fromVersion = long.MaxValue,
            int maxCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            if (!await StreamExistsAsync(streamId, cancellationToken).ConfigureAwait(false))
                throw new StreamNotFoundException(streamId);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT stream_id, version, event_type, payload_bytes, content_type, occurred_at,
                       correlation_id, causation_id, metadata_json
                FROM event_store
                WHERE stream_id = @sid AND version <= @from
                ORDER BY version DESC
                LIMIT @limit;";
            cmd.Parameters.AddWithValue("@sid", streamId);
            cmd.Parameters.AddWithValue("@from", fromVersion);
            cmd.Parameters.AddWithValue("@limit", maxCount);

            var events = new List<EventStoreRecord>();
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                events.Add(ReadRecord(reader));
            }

            var lastVersion = events.Count > 0 ? events[^1].Version : 0L;

            return new EventStoreSlice
            {
                Events = events.AsReadOnly(),
                LastVersion = lastVersion,
                IsEndOfStream = lastVersion <= 1
            };
        }

        public async Task DeleteStreamAsync(string streamId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM event_store WHERE stream_id = @sid;";
            cmd.Parameters.AddWithValue("@sid", streamId);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<bool> StreamExistsAsync(string streamId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM event_store WHERE stream_id = @sid LIMIT 1;";
            cmd.Parameters.AddWithValue("@sid", streamId);
            var count = (long)(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
            return count > 0;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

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
                CREATE TABLE IF NOT EXISTS event_store (
                    stream_id       TEXT    NOT NULL,
                    version         INTEGER NOT NULL,
                    event_type      TEXT    NOT NULL,
                    payload_bytes   BLOB    NOT NULL,
                    content_type    TEXT    NOT NULL DEFAULT 'application/json',
                    occurred_at     TEXT    NOT NULL,
                    correlation_id  TEXT,
                    causation_id    TEXT,
                    metadata_json   TEXT,
                    PRIMARY KEY (stream_id, version)
                );
                CREATE INDEX IF NOT EXISTS idx_event_store_stream ON event_store (stream_id);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }

        private static EventStoreRecord ReadRecord(SqliteDataReader r)
        {
            Dictionary<string, string>? meta = null;
            if (!r.IsDBNull(8))
            {
                var json = r.GetString(8);
                meta = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            }

            return new EventStoreRecord
            {
                StreamId = r.GetString(0),
                Version = r.GetInt64(1),
                EventType = r.GetString(2),
                PayloadBytes = (byte[])r[3],
                ContentType = r.GetString(4),
                OccurredAt = DateTimeOffset.Parse(r.GetString(5)),
                CorrelationId = r.IsDBNull(6) ? null! : r.GetString(6),
                CausationId = r.IsDBNull(7) ? null! : r.GetString(7),
                Metadata = meta ?? new Dictionary<string, string>(StringComparer.Ordinal)
            };
        }
    }
}
