using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="IIdempotencyStore"/>.</summary>
    public sealed class SqlServerIdempotencyStore : IIdempotencyStore
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerIdempotencyStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerIdempotencyStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<bool> TryClaimAsync(string idempotencyKey, TimeSpan window, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var now = DateTime.UtcNow;
            var expiresAt = now + window;
            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction();
            await using (var evict = conn.CreateCommand())
            {
                evict.Transaction = tx;
                evict.CommandText = "DELETE FROM idempotency_claims WHERE expires_at < @now;";
                evict.Parameters.AddWithValue("@now", now.ToString("o"));
                await evict.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            await using (var ins = conn.CreateCommand())
            {
                ins.Transaction = tx;
                ins.CommandText = @"IF NOT EXISTS(SELECT 1 FROM idempotency_claims WHERE idempotency_key=@key)
                    INSERT INTO idempotency_claims (idempotency_key,claimed_at,expires_at) VALUES (@key,@claimed,@expires);";
                ins.Parameters.AddWithValue("@key", idempotencyKey);
                ins.Parameters.AddWithValue("@claimed", now.ToString("o"));
                ins.Parameters.AddWithValue("@expires", expiresAt.ToString("o"));
                var rows = await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                tx.Commit();
                return rows > 0;
            }
        }

        public async Task ReleaseAsync(string idempotencyKey, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM idempotency_claims WHERE idempotency_key=@key;";
            cmd.Parameters.AddWithValue("@key", idempotencyKey);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<bool> IsSeenAsync(string idempotencyKey, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM idempotency_claims WHERE idempotency_key=@key AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@key", idempotencyKey);
            cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'idempotency_claims',N'U') IS NULL
                CREATE TABLE idempotency_claims (
                    idempotency_key NVARCHAR(500) PRIMARY KEY,
                    claimed_at NVARCHAR(50) NOT NULL, expires_at NVARCHAR(50) NOT NULL);
                IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_idempotency_expires')
                    CREATE INDEX IX_idempotency_expires ON idempotency_claims(expires_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
