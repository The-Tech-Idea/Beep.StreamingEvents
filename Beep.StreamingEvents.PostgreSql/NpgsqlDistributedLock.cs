using System;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IDistributedLock"/>.</summary>
    public sealed class NpgsqlDistributedLock : IDistributedLock
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlDistributedLock(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlDistributedLock(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<LockAcquireResult> TryAcquireAsync(string lockName, TimeSpan ttl, string ownerId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var expiresAt = now.Add(ttl);
            var token = Guid.NewGuid().ToString("N");
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct).ConfigureAwait(false);

            string? existingOwner = null;
            await using (var sel = conn.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = "SELECT owner_id,expires_at FROM distributed_locks WHERE lock_name=@n FOR UPDATE;";
                sel.Parameters.AddWithValue("@n", lockName);
                await using var r = await sel.ExecuteReaderAsync(ct).ConfigureAwait(false);
                if (await r.ReadAsync(ct).ConfigureAwait(false))
                {
                    var expiry = DateTimeOffset.Parse(r.GetString(1));
                    if (now < expiry) existingOwner = r.GetString(0);
                }
            }
            if (existingOwner != null) { await tx.RollbackAsync(ct).ConfigureAwait(false); return LockAcquireResult.NotAcquired(existingOwner); }

            await using (var upsert = conn.CreateCommand())
            {
                upsert.Transaction = tx;
                upsert.CommandText = @"INSERT INTO distributed_locks(lock_name,owner_id,lock_token,acquired_at,expires_at)
                    VALUES(@n,@o,@tok,@a,@e)
                    ON CONFLICT(lock_name) DO UPDATE SET owner_id=EXCLUDED.owner_id,lock_token=EXCLUDED.lock_token,acquired_at=EXCLUDED.acquired_at,expires_at=EXCLUDED.expires_at;";
                upsert.Parameters.AddWithValue("@n", lockName); upsert.Parameters.AddWithValue("@o", ownerId);
                upsert.Parameters.AddWithValue("@tok", token); upsert.Parameters.AddWithValue("@a", now.ToString("O"));
                upsert.Parameters.AddWithValue("@e", expiresAt.ToString("O"));
                await upsert.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return LockAcquireResult.Success(token, ownerId, expiresAt);
        }

        public async Task ReleaseAsync(string lockName, string lockToken, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_locks WHERE lock_name=@n AND lock_token=@t;";
            cmd.Parameters.AddWithValue("@n", lockName); cmd.Parameters.AddWithValue("@t", lockToken);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<bool> RenewAsync(string lockName, string lockToken, TimeSpan ttl, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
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
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM distributed_locks WHERE lock_name=@n AND owner_id=@o AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@n", lockName); cmd.Parameters.AddWithValue("@o", ownerId);
            cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
        }

        public async Task<string?> GetOwnerAsync(string lockName, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT owner_id FROM distributed_locks WHERE lock_name=@n AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@n", lockName); cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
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
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS distributed_locks(
                lock_name TEXT PRIMARY KEY, owner_id TEXT NOT NULL,
                lock_token TEXT NOT NULL, acquired_at TEXT NOT NULL, expires_at TEXT NOT NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
