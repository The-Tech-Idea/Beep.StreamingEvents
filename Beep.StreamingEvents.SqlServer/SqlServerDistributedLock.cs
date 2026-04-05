using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="IDistributedLock"/>.</summary>
    public sealed class SqlServerDistributedLock : IDistributedLock
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerDistributedLock(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerDistributedLock(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<LockAcquireResult> TryAcquireAsync(string lockName, TimeSpan ttl, string ownerId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction(System.Data.IsolationLevel.Serializable);

            string? existingOwner = null;
            await using (var sel = conn.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = "SELECT owner_id,expires_at FROM distributed_locks WITH(UPDLOCK) WHERE lock_name=@n;";
                sel.Parameters.AddWithValue("@n", lockName);
                await using var r = await sel.ExecuteReaderAsync(ct).ConfigureAwait(false);
                if (await r.ReadAsync(ct).ConfigureAwait(false))
                {
                    var expiry = DateTimeOffset.Parse(r.GetString(1));
                    if (now < expiry) { existingOwner = r.GetString(0); }
                }
            }
            if (existingOwner != null) { tx.Rollback(); return LockAcquireResult.NotAcquired(existingOwner); }

            var token = Guid.NewGuid().ToString("N");
            var expiresAt = now.Add(ttl);
            await using (var upsert = conn.CreateCommand())
            {
                upsert.Transaction = tx;
                upsert.CommandText = @"MERGE distributed_locks AS t
                    USING (VALUES(@n,@o,@tok,@a,@e)) AS s(lock_name,owner_id,lock_token,acquired_at,expires_at)
                    ON t.lock_name=s.lock_name
                    WHEN MATCHED THEN UPDATE SET owner_id=s.owner_id,lock_token=s.lock_token,acquired_at=s.acquired_at,expires_at=s.expires_at
                    WHEN NOT MATCHED THEN INSERT(lock_name,owner_id,lock_token,acquired_at,expires_at) VALUES(s.lock_name,s.owner_id,s.lock_token,s.acquired_at,s.expires_at);";
                upsert.Parameters.AddWithValue("@n", lockName); upsert.Parameters.AddWithValue("@o", ownerId);
                upsert.Parameters.AddWithValue("@tok", token); upsert.Parameters.AddWithValue("@a", now.ToString("O"));
                upsert.Parameters.AddWithValue("@e", expiresAt.ToString("O"));
                await upsert.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            tx.Commit();
            return LockAcquireResult.Success(token, ownerId, expiresAt);
        }

        public async Task ReleaseAsync(string lockName, string lockToken, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_locks WHERE lock_name=@n AND lock_token=@t;";
            cmd.Parameters.AddWithValue("@n", lockName); cmd.Parameters.AddWithValue("@t", lockToken);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<bool> RenewAsync(string lockName, string lockToken, TimeSpan ttl, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE distributed_locks SET expires_at=@e WHERE lock_name=@n AND lock_token=@t AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@e", DateTimeOffset.UtcNow.Add(ttl).ToString("O"));
            cmd.Parameters.AddWithValue("@n", lockName); cmd.Parameters.AddWithValue("@t", lockToken);
            cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
            return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) > 0;
        }

        public async Task<bool> IsHeldByAsync(string lockName, string ownerId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM distributed_locks WHERE lock_name=@n AND owner_id=@o AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@n", lockName); cmd.Parameters.AddWithValue("@o", ownerId);
            cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
        }

        public async Task<string?> GetOwnerAsync(string lockName, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT owner_id FROM distributed_locks WHERE lock_name=@n AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@n", lockName); cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
            var r = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return r as string;
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'distributed_locks',N'U') IS NULL
                CREATE TABLE distributed_locks (
                    lock_name NVARCHAR(500) PRIMARY KEY, owner_id NVARCHAR(500) NOT NULL,
                    lock_token NVARCHAR(100) NOT NULL, acquired_at NVARCHAR(50) NOT NULL, expires_at NVARCHAR(50) NOT NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
