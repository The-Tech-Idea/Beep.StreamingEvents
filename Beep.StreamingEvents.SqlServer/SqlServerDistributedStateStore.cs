using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="IDistributedStreamStateStore{T}"/> with optimistic concurrency.</summary>
    public sealed class SqlServerDistributedStateStore<T> : IDistributedStreamStateStore<T>
    {
        private readonly string _connectionString;
        private readonly StreamStateStoreOptions _options;
        private volatile bool _initialized;

        public SqlServerDistributedStateStore(BeepStreamConfigFile config, StreamStateStoreOptions? options = null)
        {
            _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";
            _options = options ?? new StreamStateStoreOptions();
        }

        public SqlServerDistributedStateStore(string connectionString, StreamStateStoreOptions? options = null)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _options = options ?? new StreamStateStoreOptions();
        }

        private string Pk(string key) =>
            string.IsNullOrEmpty(_options.KeyPrefix) ? key : $"{_options.KeyPrefix}:{key}";

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private static StateStoreEntry<T>? ReadEntry(SqlDataReader r)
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
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT state_key,value_json,version,updated_at,expires_at FROM distributed_state_store WHERE state_key=@k;";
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
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"MERGE distributed_state_store AS t
                USING(VALUES(@k,@v,@u,@e)) AS s(state_key,value_json,updated_at,expires_at)
                ON t.state_key=s.state_key
                WHEN MATCHED THEN UPDATE SET value_json=s.value_json,version=t.version+1,updated_at=s.updated_at,expires_at=s.expires_at
                WHEN NOT MATCHED THEN INSERT(state_key,value_json,version,updated_at,expires_at) VALUES(s.state_key,s.value_json,1,s.updated_at,s.expires_at);
                SELECT state_key,value_json,version,updated_at,expires_at FROM distributed_state_store WHERE state_key=@k;";
            cmd.Parameters.AddWithValue("@k", pk); cmd.Parameters.AddWithValue("@v", valueJson);
            cmd.Parameters.AddWithValue("@u", now.ToString("O"));
            cmd.Parameters.AddWithValue("@e", expiresAt.HasValue ? expiresAt.Value.ToString("O") : (object)DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await r.NextResultAsync(cancellationToken).ConfigureAwait(false);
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
            await using var conn = OpenConnection();
            if (expectedVersion == 0)
            {
                await using var ins = conn.CreateCommand();
                ins.CommandText = @"INSERT INTO distributed_state_store(state_key,value_json,version,updated_at,expires_at)
                    SELECT @k,@v,1,@u,@e WHERE NOT EXISTS(SELECT 1 FROM distributed_state_store WHERE state_key=@k AND (expires_at IS NULL OR expires_at>@now));";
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
                WHERE state_key=@k AND version=@ev;";
            upd.Parameters.AddWithValue("@k", pk); upd.Parameters.AddWithValue("@v", valueJson);
            upd.Parameters.AddWithValue("@u", now.ToString("O"));
            upd.Parameters.AddWithValue("@e", expiresAt.HasValue ? expiresAt.Value.ToString("O") : (object)DBNull.Value);
            upd.Parameters.AddWithValue("@ev", expectedVersion);
            var affected = await upd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (affected == 0) throw new OptimisticConcurrencyException(key, expectedVersion, -1);
            return new StateStoreEntry<T> { Key = pk, Value = value, Version = expectedVersion + 1, UpdatedAt = now, ExpiresAt = expiresAt };
        }

        public async Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_state_store WHERE state_key=@k;";
            cmd.Parameters.AddWithValue("@k", Pk(key));
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }

        public async Task<bool> DeleteIfVersionAsync(string key, long expectedVersion, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM distributed_state_store WHERE state_key=@k AND version=@ev;";
            cmd.Parameters.AddWithValue("@k", Pk(key)); cmd.Parameters.AddWithValue("@ev", expectedVersion);
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }

        public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT expires_at FROM distributed_state_store WHERE state_key=@k;";
            cmd.Parameters.AddWithValue("@k", Pk(key));
            var r = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (r is null || r is DBNull) return false;
            if (r is string s && !string.IsNullOrEmpty(s)) return DateTimeOffset.UtcNow <= DateTimeOffset.Parse(s);
            return true;
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> ScanAsync(string prefix, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT state_key,value_json,version,updated_at,expires_at FROM distributed_state_store WHERE state_key LIKE @p;";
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
                await using var conn = OpenConnection();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT state_key,value_json,version,updated_at,expires_at FROM distributed_state_store WHERE state_key=@k;";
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
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'distributed_state_store',N'U') IS NULL
                CREATE TABLE distributed_state_store (
                    state_key NVARCHAR(500) PRIMARY KEY, value_json NVARCHAR(MAX) NOT NULL,
                    version BIGINT NOT NULL DEFAULT 1, updated_at NVARCHAR(50) NOT NULL, expires_at NVARCHAR(50) NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
