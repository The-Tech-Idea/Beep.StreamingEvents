using System;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IIdempotencyStore"/>.</summary>
    public sealed class NpgsqlIdempotencyStore : IIdempotencyStore
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlIdempotencyStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlIdempotencyStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<bool> TryClaimAsync(string idempotencyKey, TimeSpan window, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var now = DateTime.UtcNow;
            var expiresAt = now + window;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            // evict expired then try insert
            await using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM idempotency_claims WHERE expires_at<@now;";
            del.Parameters.AddWithValue("@now", now.ToString("o"));
            await del.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

            await using var ins = conn.CreateCommand();
            ins.CommandText = @"INSERT INTO idempotency_claims(idempotency_key,claimed_at,expires_at)
                VALUES(@key,@claimed,@expires) ON CONFLICT DO NOTHING;";
            ins.Parameters.AddWithValue("@key", idempotencyKey);
            ins.Parameters.AddWithValue("@claimed", now.ToString("o"));
            ins.Parameters.AddWithValue("@expires", expiresAt.ToString("o"));
            return await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false) > 0;
        }

        public async Task ReleaseAsync(string idempotencyKey, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM idempotency_claims WHERE idempotency_key=@key;";
            cmd.Parameters.AddWithValue("@key", idempotencyKey);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<bool> IsSeenAsync(string idempotencyKey, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM idempotency_claims WHERE idempotency_key=@key AND expires_at>@now LIMIT 1;";
            cmd.Parameters.AddWithValue("@key", idempotencyKey);
            cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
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
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS idempotency_claims(
                idempotency_key TEXT PRIMARY KEY, claimed_at TEXT NOT NULL, expires_at TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS IX_idempotency_expires ON idempotency_claims(expires_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
