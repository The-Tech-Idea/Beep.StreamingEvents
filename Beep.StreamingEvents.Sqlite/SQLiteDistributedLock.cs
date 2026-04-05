using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IDistributedLock"/> using TTL-guarded rows.
    /// Thread-safe: row-level UPSERT inside transactions provides mutual exclusion.
    /// </summary>
    public sealed class SQLiteDistributedLock : IDistributedLock
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteDistributedLock(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteDistributedLock(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── IDistributedLock ──────────────────────────────────────────────────

        public async Task<LockAcquireResult> TryAcquireAsync(
            string lockName, TimeSpan ttl, string ownerId,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;

            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction();

            // Check for existing, non-expired lock
            await using (var sel = conn.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = "SELECT owner_id, lock_token, expires_at FROM distributed_locks WHERE lock_name = @n;";
                sel.Parameters.AddWithValue("@n", lockName);

                await using var reader = await sel.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (reader.Read())
                {
                    var existingExpiry = DateTimeOffset.Parse(reader.GetString(2));
                    if (now < existingExpiry)
                    {
                        // Lock held by someone else
                        return LockAcquireResult.NotAcquired(reader.GetString(0));
                    }
                    // Expired — will be overwritten below
                }
            }

            var token = Guid.NewGuid().ToString("N");
            var expiresAt = now.Add(ttl);

            await using (var upsert = conn.CreateCommand())
            {
                upsert.Transaction = tx;
                upsert.CommandText = @"
                    INSERT INTO distributed_locks (lock_name, owner_id, lock_token, acquired_at, expires_at)
                    VALUES (@n, @o, @t, @a, @e)
                    ON CONFLICT(lock_name) DO UPDATE SET
                        owner_id = excluded.owner_id,
                        lock_token = excluded.lock_token,
                        acquired_at = excluded.acquired_at,
                        expires_at = excluded.expires_at;";
                upsert.Parameters.AddWithValue("@n", lockName);
                upsert.Parameters.AddWithValue("@o", ownerId);
                upsert.Parameters.AddWithValue("@t", token);
                upsert.Parameters.AddWithValue("@a", now.ToString("O"));
                upsert.Parameters.AddWithValue("@e", expiresAt.ToString("O"));
                await upsert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            tx.Commit();
            return LockAcquireResult.Success(token, ownerId, expiresAt);
        }

        public async Task ReleaseAsync(
            string lockName, string lockToken,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_locks WHERE lock_name = @n AND lock_token = @t;";
            cmd.Parameters.AddWithValue("@n", lockName);
            cmd.Parameters.AddWithValue("@t", lockToken);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<bool> RenewAsync(
            string lockName, string lockToken, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var expiresAt = DateTimeOffset.UtcNow.Add(ttl);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE distributed_locks SET expires_at = @e WHERE lock_name = @n AND lock_token = @t;";
            cmd.Parameters.AddWithValue("@e", expiresAt.ToString("O"));
            cmd.Parameters.AddWithValue("@n", lockName);
            cmd.Parameters.AddWithValue("@t", lockToken);
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }

        public async Task<bool> IsHeldByAsync(
            string lockName, string ownerId,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM distributed_locks WHERE lock_name = @n AND owner_id = @o AND expires_at > @now;";
            cmd.Parameters.AddWithValue("@n", lockName);
            cmd.Parameters.AddWithValue("@o", ownerId);
            cmd.Parameters.AddWithValue("@now", now.ToString("O"));
            return await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) != null;
        }

        public async Task<string> GetOwnerAsync(
            string lockName,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT owner_id FROM distributed_locks WHERE lock_name = @n AND expires_at > @now;";
            cmd.Parameters.AddWithValue("@n", lockName);
            cmd.Parameters.AddWithValue("@now", now.ToString("O"));
            var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return result as string;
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
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS distributed_locks (
                    lock_name   TEXT PRIMARY KEY,
                    owner_id    TEXT NOT NULL,
                    lock_token  TEXT NOT NULL,
                    acquired_at TEXT NOT NULL,
                    expires_at  TEXT NOT NULL
                );";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
