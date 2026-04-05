using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="ISnapshotStore{TState}"/>.</summary>
    public sealed class SqlServerSnapshotStore<TState> : ISnapshotStore<TState>
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerSnapshotStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerSnapshotStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task SaveSnapshotAsync(SnapshotRecord<TState> snapshot, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"MERGE snapshot_store AS t
                USING (VALUES(@sid,@stid,@v,@s,@c)) AS src(snapshot_id,stream_id,at_version,state_json,created_at)
                ON t.snapshot_id=src.snapshot_id
                WHEN MATCHED THEN UPDATE SET state_json=src.state_json,created_at=src.created_at
                WHEN NOT MATCHED THEN INSERT(snapshot_id,stream_id,at_version,state_json,created_at)
                    VALUES(src.snapshot_id,src.stream_id,src.at_version,src.state_json,src.created_at);";
            cmd.Parameters.AddWithValue("@sid", snapshot.SnapshotId);
            cmd.Parameters.AddWithValue("@stid", snapshot.StreamId);
            cmd.Parameters.AddWithValue("@v", snapshot.AtVersion);
            cmd.Parameters.AddWithValue("@s", JsonSerializer.Serialize(snapshot.State));
            cmd.Parameters.AddWithValue("@c", snapshot.CreatedAt.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<SnapshotRecord<TState>?> TryLoadLatestAsync(string streamId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT TOP(1) snapshot_id,stream_id,at_version,state_json,created_at
                FROM snapshot_store WHERE stream_id=@stid ORDER BY at_version DESC;";
            cmd.Parameters.AddWithValue("@stid", streamId);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await r.ReadAsync(ct).ConfigureAwait(false)) return null;
            return new SnapshotRecord<TState> { SnapshotId=r.GetString(0), StreamId=r.GetString(1), AtVersion=r.GetInt64(2),
                State=JsonSerializer.Deserialize<TState>(r.GetString(3))!, CreatedAt=DateTimeOffset.Parse(r.GetString(4)) };
        }

        public async Task DeleteSnapshotsOlderThanAsync(string streamId, long olderThanVersion, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM snapshot_store WHERE stream_id=@stid AND at_version<@v;";
            cmd.Parameters.AddWithValue("@stid", streamId); cmd.Parameters.AddWithValue("@v", olderThanVersion);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<SnapshotRecord<TState>>> ListSnapshotsAsync(string streamId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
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

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'snapshot_store',N'U') IS NULL
                CREATE TABLE snapshot_store (
                    snapshot_id NVARCHAR(200) PRIMARY KEY, stream_id NVARCHAR(500) NOT NULL,
                    at_version BIGINT NOT NULL, state_json NVARCHAR(MAX) NOT NULL, created_at NVARCHAR(50) NOT NULL);
                IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_snapshot_stream')
                    CREATE INDEX IX_snapshot_stream ON snapshot_store(stream_id,at_version DESC);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
