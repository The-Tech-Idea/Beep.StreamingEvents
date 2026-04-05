using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="ISnapshotStore{TState}"/>.</summary>
    public sealed class NpgsqlSnapshotStore<TState> : ISnapshotStore<TState>
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlSnapshotStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlSnapshotStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task SaveSnapshotAsync(SnapshotRecord<TState> snapshot, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO snapshot_store(snapshot_id,stream_id,at_version,state_json,created_at)
                VALUES(@sid,@stid,@v,@s,@c)
                ON CONFLICT(snapshot_id) DO UPDATE SET state_json=EXCLUDED.state_json,created_at=EXCLUDED.created_at;";
            cmd.Parameters.AddWithValue("@sid", snapshot.SnapshotId); cmd.Parameters.AddWithValue("@stid", snapshot.StreamId);
            cmd.Parameters.AddWithValue("@v", snapshot.AtVersion); cmd.Parameters.AddWithValue("@s", JsonSerializer.Serialize(snapshot.State));
            cmd.Parameters.AddWithValue("@c", snapshot.CreatedAt.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<SnapshotRecord<TState>?> TryLoadLatestAsync(string streamId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT snapshot_id,stream_id,at_version,state_json,created_at FROM snapshot_store WHERE stream_id=@stid ORDER BY at_version DESC LIMIT 1;";
            cmd.Parameters.AddWithValue("@stid", streamId);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await r.ReadAsync(ct).ConfigureAwait(false)) return null;
            return new SnapshotRecord<TState> { SnapshotId=r.GetString(0), StreamId=r.GetString(1), AtVersion=r.GetInt64(2),
                State=JsonSerializer.Deserialize<TState>(r.GetString(3))!, CreatedAt=DateTimeOffset.Parse(r.GetString(4)) };
        }

        public async Task DeleteSnapshotsOlderThanAsync(string streamId, long olderThanVersion, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM snapshot_store WHERE stream_id=@stid AND at_version<@v;";
            cmd.Parameters.AddWithValue("@stid", streamId); cmd.Parameters.AddWithValue("@v", olderThanVersion);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<SnapshotRecord<TState>>> ListSnapshotsAsync(string streamId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT snapshot_id,stream_id,at_version,state_json,created_at FROM snapshot_store WHERE stream_id=@stid ORDER BY at_version DESC;";
            cmd.Parameters.AddWithValue("@stid", streamId);
            var results = new List<SnapshotRecord<TState>>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
                results.Add(new SnapshotRecord<TState> { SnapshotId=r.GetString(0), StreamId=r.GetString(1), AtVersion=r.GetInt64(2),
                    State=JsonSerializer.Deserialize<TState>(r.GetString(3))!, CreatedAt=DateTimeOffset.Parse(r.GetString(4)) });
            return results;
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
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS snapshot_store(
                snapshot_id TEXT PRIMARY KEY, stream_id TEXT NOT NULL,
                at_version BIGINT NOT NULL, state_json TEXT NOT NULL, created_at TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS IX_snapshot_stream ON snapshot_store(stream_id,at_version DESC);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
