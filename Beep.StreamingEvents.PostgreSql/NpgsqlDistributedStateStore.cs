using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IDistributedStreamStateStore{T}"/>.</summary>
    public sealed class NpgsqlDistributedStateStore<T> : IDistributedStreamStateStore<T>
    {
        private readonly string _connectionString;
        private readonly StreamStateStoreOptions _options;
        private volatile bool _initialized;

        public NpgsqlDistributedStateStore(BeepStreamConfigFile config, StreamStateStoreOptions? options = null)
        {
            _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";
            _options = options ?? new StreamStateStoreOptions();
        }

        public NpgsqlDistributedStateStore(string connectionString, StreamStateStoreOptions? options = null)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _options = options ?? new StreamStateStoreOptions();
        }

        private string Pk(string key) =>
            string.IsNullOrEmpty(_options.KeyPrefix) ? key : $"{_options.KeyPrefix}:{key}";

        private Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString);
            return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private static StateStoreEntry<T>? ReadEntry(NpgsqlDataReader r)
        {
            var expiresStr = r.IsDBNull(4) ? null : r.GetString(4);
            var expiresAt = expiresStr is not null ? DateTimeOffset.Parse(expiresStr) : (DateTimeOffset?)null;
            if (expiresAt.HasValue && DateTimeOffset.UtcNow > expiresAt.Value) return null;
            return new StateStoreEntry<T>
            {
                Key = r.GetString(0), Value = JsonSerializer.Deserialize<T>(r.GetString(1))!,
                Version = r.GetInt64(2), UpdatedAt = DateTimeOffset.Parse(r.GetString(3)), ExpiresAt = expiresAt
            };
        }

        public async Task<StateStoreEntry<T>> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT key,value_json,version,updated_at,expires_at FROM distributed_state_store WHERE key=@k;";
            cmd.Parameters.AddWithValue("@k", Pk(key));
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await r.ReadAsync(cancellationToken).ConfigureAwait(false)) return null!;
            return ReadEntry(r)!;
        }

        public async Task<StateStoreEntry<T>> SetAsync(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Pk(key); var now = DateTimeOffset.UtcNow;
            var effective = ttl ?? _options.DefaultTtl;
            var expiresAt = effective.HasValue ? now.Add(effective.Value) : (DateTimeOffset?)null;
            var valueJson = JsonSerializer.Serialize(value);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO distributed_state_store(key,value_json,version,updated_at,expires_at)
                VALUES(@k,@v,1,@u,@e)
                ON CONFLICT(key) DO UPDATE SET value_json=EXCLUDED.value_json,version=distributed_state_store.version+1,updated_at=EXCLUDED.updated_at,expires_at=EXCLUDED.expires_at
                RETURNING key,value_json,version,updated_at,expires_at;";
            cmd.Parameters.AddWithValue("@k", pk); cmd.Parameters.AddWithValue("@v", valueJson);
            cmd.Parameters.AddWithValue("@u", now.ToString("O"));
            cmd.Parameters.AddWithValue("@e", expiresAt.HasValue ? expiresAt.Value.ToString("O") : (object)DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await r.ReadAsync(cancellationToken).ConfigureAwait(false);
            return ReadEntry(r)!;
        }

        public async Task<StateStoreEntry<T>> SetIfVersionAsync(string key, T value, long expectedVersion, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Pk(key); var now = DateTimeOffset.UtcNow;
            var effective = ttl ?? _options.DefaultTtl;
            var expiresAt = effective.HasValue ? now.Add(effective.Value) : (DateTimeOffset?)null;
            var valueJson = JsonSerializer.Serialize(value);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            if (expectedVersion == 0)
            {
                await using var ins = conn.CreateCommand();
                ins.CommandText = @"INSERT INTO distributed_state_store(key,value_json,version,updated_at,expires_at)
                    VALUES(@k,@v,1,@u,@e) ON CONFLICT(key) DO UPDATE SET
                    value_json=EXCLUDED.value_json,version=1,updated_at=EXCLUDED.updated_at,expires_at=EXCLUDED.expires_at
                    WHERE distributed_state_store.expires_at IS NOT NULL AND distributed_state_store.expires_at<@now;";
                ins.Parameters.AddWithValue("@k", pk); ins.Parameters.AddWithValue("@v", valueJson);
                ins.Parameters.AddWithValue("@u", now.ToString("O"));
                ins.Parameters.AddWithValue("@e", expiresAt.HasValue ? expiresAt.Value.ToString("O") : (object)DBNull.Value);
                ins.Parameters.AddWithValue("@now", now.ToString("O"));
                var rows = await ins.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                if (rows == 0) throw new OptimisticConcurrencyException(key, 0, -1);
                return new StateStoreEntry<T> { Key = pk, Value = value, Version = 1, UpdatedAt = now, ExpiresAt = expiresAt };
            }
            await using var upd = conn.CreateCommand();
            upd.CommandText = @"UPDATE distributed_state_store SET value_json=@v,version=version+1,updated_at=@u,expires_at=@e
                WHERE key=@k AND version=@ev RETURNING version;";
            upd.Parameters.AddWithValue("@k", pk); upd.Parameters.AddWithValue("@v", valueJson);
            upd.Parameters.AddWithValue("@u", now.ToString("O"));
            upd.Parameters.AddWithValue("@e", expiresAt.HasValue ? expiresAt.Value.ToString("O") : (object)DBNull.Value);
            upd.Parameters.AddWithValue("@ev", expectedVersion);
            var newVer = await upd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (newVer is null || newVer is DBNull) throw new OptimisticConcurrencyException(key, expectedVersion, -1);
            return new StateStoreEntry<T> { Key = pk, Value = value, Version = Convert.ToInt64(newVer), UpdatedAt = now, ExpiresAt = expiresAt };
        }

        public async Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_state_store WHERE key=@k;";
            cmd.Parameters.AddWithValue("@k", Pk(key));
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }

        public async Task<bool> DeleteIfVersionAsync(string key, long expectedVersion, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_state_store WHERE key=@k AND version=@ev;";
            cmd.Parameters.AddWithValue("@k", Pk(key)); cmd.Parameters.AddWithValue("@ev", expectedVersion);
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }

        public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT expires_at FROM distributed_state_store WHERE key=@k;";
            cmd.Parameters.AddWithValue("@k", Pk(key));
            var r = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (r is null || r is DBNull) return false;
            if (r is string s && !string.IsNullOrEmpty(s)) return DateTimeOffset.UtcNow <= DateTimeOffset.Parse(s);
            return true;
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> ScanAsync(string prefix, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT key,value_json,version,updated_at,expires_at FROM distributed_state_store WHERE key LIKE @p;";
            cmd.Parameters.AddWithValue("@p", Pk(prefix) + "%");
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var entry = ReadEntry(r);
                if (entry is not null) yield return entry;
            }
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> WatchAsync(
            string key, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var pk = Pk(key);
            long lastVersion = -1;
            while (!cancellationToken.IsCancellationRequested)
            {
                await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT key, value_json, version, updated_at, expires_at FROM distributed_state_store WHERE key=@k;";
                cmd.Parameters.AddWithValue("@k", pk);
                await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var entry = ReadEntry(r);
                    if (entry is not null && entry.Version != lastVersion)
                    {
                        lastVersion = entry.Version;
                        yield return entry;
                    }
                }
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS distributed_state_store(
                key TEXT PRIMARY KEY, value_json TEXT NOT NULL,
                version BIGINT NOT NULL DEFAULT 1, updated_at TEXT NOT NULL, expires_at TEXT);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
