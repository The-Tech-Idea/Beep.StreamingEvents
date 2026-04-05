using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IIdempotencyStore"/> for durable deduplication tracking.
    /// Expired claims are lazily evicted on each <see cref="TryClaimAsync"/> call.
    /// </summary>
    public sealed class SQLiteIdempotencyStore : IIdempotencyStore
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteIdempotencyStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteIdempotencyStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        public async Task<bool> TryClaimAsync(string idempotencyKey, TimeSpan window, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            var now = DateTime.UtcNow;
            var expiresAt = now + window;

            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            // Lazy eviction of expired claims
            using (var evict = conn.CreateCommand())
            {
                evict.Transaction = tx;
                evict.CommandText = "DELETE FROM idempotency_claims WHERE expires_at < @now;";
                evict.Parameters.AddWithValue("@now", now.ToString("o"));
                await evict.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            // Atomic claim — INSERT OR IGNORE returns 0 changes if key already exists
            using (var insert = conn.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText = @"
                    INSERT OR IGNORE INTO idempotency_claims (idempotency_key, claimed_at, expires_at)
                    VALUES (@key, @claimed, @expires);";
                insert.Parameters.AddWithValue("@key", idempotencyKey);
                insert.Parameters.AddWithValue("@claimed", now.ToString("o"));
                insert.Parameters.AddWithValue("@expires", expiresAt.ToString("o"));
                var changes = await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                tx.Commit();
                return changes > 0;
            }
        }

        public async Task ReleaseAsync(string idempotencyKey, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM idempotency_claims WHERE idempotency_key = @key;";
            cmd.Parameters.AddWithValue("@key", idempotencyKey);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<bool> IsSeenAsync(string idempotencyKey, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT 1 FROM idempotency_claims
                WHERE idempotency_key = @key AND expires_at > @now
                LIMIT 1;";
            cmd.Parameters.AddWithValue("@key", idempotencyKey);
            cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
            var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return result is not null;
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
                CREATE TABLE IF NOT EXISTS idempotency_claims (
                    idempotency_key TEXT PRIMARY KEY,
                    claimed_at TEXT NOT NULL,
                    expires_at TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_idempotency_expires ON idempotency_claims (expires_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
