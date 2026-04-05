using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="ISnapshotStore{TState}"/>.
    /// Table: <c>snapshot_store</c> keyed by (stream_id, at_version).
    /// TState is serialized as JSON.
    /// </summary>
    public sealed class SQLiteSnapshotStore<TState> : ISnapshotStore<TState>
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteSnapshotStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteSnapshotStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── ISnapshotStore ────────────────────────────────────────────────────

        public async Task SaveSnapshotAsync(
            SnapshotRecord<TState> snapshot,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO snapshot_store (snapshot_id, stream_id, at_version, state_json, created_at)
                VALUES (@sid, @stid, @v, @s, @c)
                ON CONFLICT(snapshot_id) DO UPDATE SET
                    state_json = excluded.state_json,
                    created_at = excluded.created_at";
            cmd.Parameters.AddWithValue("@sid", snapshot.SnapshotId);
            cmd.Parameters.AddWithValue("@stid", snapshot.StreamId);
            cmd.Parameters.AddWithValue("@v", snapshot.AtVersion);
            cmd.Parameters.AddWithValue("@s", JsonSerializer.Serialize(snapshot.State));
            cmd.Parameters.AddWithValue("@c", snapshot.CreatedAt.ToString("O"));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<SnapshotRecord<TState>?> TryLoadLatestAsync(
            string streamId,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT snapshot_id, at_version, state_json, created_at
                FROM   snapshot_store
                WHERE  stream_id = @stid
                ORDER  BY at_version DESC
                LIMIT  1";
            cmd.Parameters.AddWithValue("@stid", streamId);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;
            return ReadRecord(reader, streamId);
        }

        public async Task DeleteSnapshotsOlderThanAsync(
            string streamId,
            long olderThanVersion,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM snapshot_store WHERE stream_id = @stid AND at_version < @v";
            cmd.Parameters.AddWithValue("@stid", streamId);
            cmd.Parameters.AddWithValue("@v", olderThanVersion);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<SnapshotRecord<TState>>> ListSnapshotsAsync(
            string streamId,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT snapshot_id, at_version, state_json, created_at
                FROM   snapshot_store
                WHERE  stream_id = @stid
                ORDER  BY at_version DESC";
            cmd.Parameters.AddWithValue("@stid", streamId);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var list = new List<SnapshotRecord<TState>>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                list.Add(ReadRecord(reader, streamId));
            return list.AsReadOnly();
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
                CREATE TABLE IF NOT EXISTS snapshot_store (
                    snapshot_id TEXT    PRIMARY KEY,
                    stream_id   TEXT    NOT NULL,
                    at_version  INTEGER NOT NULL,
                    state_json  TEXT    NOT NULL,
                    created_at  TEXT    NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_snap_stream ON snapshot_store(stream_id, at_version DESC);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }

        private static SnapshotRecord<TState> ReadRecord(SqliteDataReader reader, string streamId) => new()
        {
            SnapshotId = reader.GetString(0),
            StreamId   = streamId,
            AtVersion  = reader.GetInt64(1),
            State      = JsonSerializer.Deserialize<TState>(reader.GetString(2))!,
            CreatedAt  = DateTimeOffset.Parse(reader.GetString(3))
        };
    }
}
