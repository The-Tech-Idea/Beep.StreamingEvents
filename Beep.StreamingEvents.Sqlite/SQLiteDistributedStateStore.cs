using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IDistributedStreamStateStore{T}"/>.
    /// Table: <c>distributed_state_store</c> with versioned entries, TTL support,
    /// optimistic concurrency, prefix scanning, and change watching.
    /// </summary>
    public sealed class SQLiteDistributedStateStore<T> : IDistributedStreamStateStore<T>
    {
        private readonly string _connectionString;
        private readonly StreamStateStoreOptions _options;
        private bool _initialized;

        public SQLiteDistributedStateStore(BeepStreamConfigFile config, StreamStateStoreOptions? options = null)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
            _options = options ?? new StreamStateStoreOptions();
        }

        public SQLiteDistributedStateStore(string connectionString, StreamStateStoreOptions? options = null)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _options = options ?? new StreamStateStoreOptions();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string Prefix(string key) =>
            string.IsNullOrEmpty(_options.KeyPrefix) ? key : $"{_options.KeyPrefix}:{key}";

        private DateTimeOffset? CalcExpiry(TimeSpan? ttl)
        {
            var effective = ttl ?? _options.DefaultTtl;
            return effective.HasValue ? DateTimeOffset.UtcNow.Add(effective.Value) : null;
        }

        private SqliteConnection OpenConnection()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        private static StateStoreEntry<T>? ReadEntry(SqliteDataReader reader)
        {
            var key        = reader.GetString(0);
            var valueJson  = reader.GetString(1);
            var version    = reader.GetInt64(2);
            var updatedAt  = DateTimeOffset.Parse(reader.GetString(3));
            var expiresStr = reader.IsDBNull(4) ? null : reader.GetString(4);
            var expiresAt  = expiresStr is not null ? DateTimeOffset.Parse(expiresStr) : (DateTimeOffset?)null;

            var entry = new StateStoreEntry<T>
            {
                Key       = key,
                Value     = JsonSerializer.Deserialize<T>(valueJson)!,
                Version   = version,
                UpdatedAt = updatedAt,
                ExpiresAt = expiresAt
            };

            return entry.IsExpired ? null : entry;
        }

        // ── IDistributedStreamStateStore<T> ───────────────────────────────────

        public async Task<StateStoreEntry<T>> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Prefix(key);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT key, value_json, version, updated_at, expires_at FROM distributed_state_store WHERE key = @k";
            cmd.Parameters.AddWithValue("@k", pk);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null!;
            return ReadEntry(reader)!;
        }

        public async Task<StateStoreEntry<T>> SetAsync(
            string key,
            T value,
            TimeSpan? ttl = null,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Prefix(key);
            var now = DateTimeOffset.UtcNow;
            var expiry = CalcExpiry(ttl);
            var valueJson = JsonSerializer.Serialize(value);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            // UPSERT: increment version on conflict
            cmd.CommandText = @"
                INSERT INTO distributed_state_store (key, value_json, version, updated_at, expires_at)
                VALUES (@k, @v, 1, @u, @e)
                ON CONFLICT(key) DO UPDATE SET
                    value_json = excluded.value_json,
                    version    = distributed_state_store.version + 1,
                    updated_at = excluded.updated_at,
                    expires_at = excluded.expires_at
                RETURNING key, value_json, version, updated_at, expires_at";
            cmd.Parameters.AddWithValue("@k", pk);
            cmd.Parameters.AddWithValue("@v", valueJson);
            cmd.Parameters.AddWithValue("@u", now.ToString("O"));
            cmd.Parameters.AddWithValue("@e", expiry.HasValue ? expiry.Value.ToString("O") : (object)DBNull.Value);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            return ReadEntry(reader)!;
        }

        public async Task<StateStoreEntry<T>> SetIfVersionAsync(
            string key,
            T value,
            long expectedVersion,
            TimeSpan? ttl = null,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Prefix(key);
            var now = DateTimeOffset.UtcNow;
            var expiry = CalcExpiry(ttl);
            var valueJson = JsonSerializer.Serialize(value);

            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            if (expectedVersion == 0)
            {
                // Insert-if-absent
                using var chkCmd = conn.CreateCommand();
                chkCmd.Transaction = tx;
                chkCmd.CommandText = @"
                    SELECT version, expires_at FROM distributed_state_store WHERE key = @k";
                chkCmd.Parameters.AddWithValue("@k", pk);
                using var chkReader = await chkCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (await chkReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    // Exists — check if expired
                    var exStr = chkReader.IsDBNull(1) ? null : chkReader.GetString(1);
                    var isExpired = exStr is not null && DateTimeOffset.UtcNow > DateTimeOffset.Parse(exStr);
                    if (!isExpired)
                    {
                        var actualVersion = chkReader.GetInt64(0);
                        throw new OptimisticConcurrencyException(key, expectedVersion, actualVersion);
                    }
                }
                chkReader.Close();

                // Insert or replace expired
                using var insCmd = conn.CreateCommand();
                insCmd.Transaction = tx;
                insCmd.CommandText = @"
                    INSERT INTO distributed_state_store (key, value_json, version, updated_at, expires_at)
                    VALUES (@k, @v, 1, @u, @e)
                    ON CONFLICT(key) DO UPDATE SET
                        value_json = excluded.value_json,
                        version    = 1,
                        updated_at = excluded.updated_at,
                        expires_at = excluded.expires_at";
                insCmd.Parameters.AddWithValue("@k", pk);
                insCmd.Parameters.AddWithValue("@v", valueJson);
                insCmd.Parameters.AddWithValue("@u", now.ToString("O"));
                insCmd.Parameters.AddWithValue("@e", expiry.HasValue ? expiry.Value.ToString("O") : (object)DBNull.Value);
                await insCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                tx.Commit();

                return new StateStoreEntry<T>
                {
                    Key = pk, Value = value, Version = 1, UpdatedAt = now, ExpiresAt = expiry
                };
            }

            // Normal CAS
            using var updCmd = conn.CreateCommand();
            updCmd.Transaction = tx;
            updCmd.CommandText = @"
                UPDATE distributed_state_store
                SET    value_json = @v, version = version + 1, updated_at = @u, expires_at = @e
                WHERE  key = @k AND version = @ev";
            updCmd.Parameters.AddWithValue("@k", pk);
            updCmd.Parameters.AddWithValue("@v", valueJson);
            updCmd.Parameters.AddWithValue("@u", now.ToString("O"));
            updCmd.Parameters.AddWithValue("@e", expiry.HasValue ? expiry.Value.ToString("O") : (object)DBNull.Value);
            updCmd.Parameters.AddWithValue("@ev", expectedVersion);
            var rows = await updCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            if (rows == 0)
            {
                // Check what the actual version is for the error message
                long actual = 0;
                using var peekCmd = conn.CreateCommand();
                peekCmd.Transaction = tx;
                peekCmd.CommandText = "SELECT version FROM distributed_state_store WHERE key = @k";
                peekCmd.Parameters.AddWithValue("@k", pk);
                var peekResult = await peekCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                if (peekResult is not null && peekResult is not DBNull)
                    actual = Convert.ToInt64(peekResult);
                throw new OptimisticConcurrencyException(key, expectedVersion, actual);
            }

            tx.Commit();
            return new StateStoreEntry<T>
            {
                Key = pk, Value = value, Version = expectedVersion + 1, UpdatedAt = now, ExpiresAt = expiry
            };
        }

        public async Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Prefix(key);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_state_store WHERE key = @k";
            cmd.Parameters.AddWithValue("@k", pk);
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }

        public async Task<bool> DeleteIfVersionAsync(
            string key,
            long expectedVersion,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Prefix(key);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_state_store WHERE key = @k AND version = @ev";
            cmd.Parameters.AddWithValue("@k", pk);
            cmd.Parameters.AddWithValue("@ev", expectedVersion);
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }

        public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Prefix(key);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT expires_at FROM distributed_state_store WHERE key = @k";
            cmd.Parameters.AddWithValue("@k", pk);
            var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (result is null || result is DBNull)
                return result is not null && result is not DBNull; // null = not found
            // Has expires_at: check if expired
            return DateTimeOffset.UtcNow <= DateTimeOffset.Parse((string)result);
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> ScanAsync(
            string prefix,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Prefix(prefix);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT key, value_json, version, updated_at, expires_at
                FROM   distributed_state_store
                WHERE  key LIKE @p";
            cmd.Parameters.AddWithValue("@p", pk + "%");
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var entry = ReadEntry(reader);
                if (entry is not null)
                    yield return entry;
            }
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> WatchAsync(
            string key,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            // SQLite does not support native change notifications.
            // Poll-based implementation: check for version changes periodically.
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Prefix(key);
            long lastVersion = -1;

            while (!cancellationToken.IsCancellationRequested)
            {
                using var conn = OpenConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT key, value_json, version, updated_at, expires_at FROM distributed_state_store WHERE key = @k";
                cmd.Parameters.AddWithValue("@k", pk);
                using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var entry = ReadEntry(reader);
                    if (entry is not null && entry.Version != lastVersion)
                    {
                        lastVersion = entry.Version;
                        yield return entry;
                    }
                }

                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }

        // ── Schema ────────────────────────────────────────────────────────────

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS distributed_state_store (
                    key        TEXT    PRIMARY KEY,
                    value_json TEXT    NOT NULL,
                    version    INTEGER NOT NULL DEFAULT 1,
                    updated_at TEXT    NOT NULL,
                    expires_at TEXT
                );
                CREATE INDEX IF NOT EXISTS idx_dss_expires ON distributed_state_store(expires_at) WHERE expires_at IS NOT NULL;";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
