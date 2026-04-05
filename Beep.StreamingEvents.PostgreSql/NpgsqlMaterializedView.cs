using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// PostgreSQL-backed <see cref="IMaterializedView{TKey,TValue}"/>.
    /// Table: <c>materialized_view</c> with UPSERT semantics.
    /// TKey and TValue are JSON-serialized.
    /// </summary>
    public sealed class NpgsqlMaterializedView<TKey, TValue> : IMaterializedView<TKey, TValue>
    {
        private readonly string _connectionString;
        private readonly string _viewName;
        private volatile bool _initialized;

        public event EventHandler<MaterializedViewUpdatedArgs<TKey, TValue>>? OnUpdated;

        public NpgsqlMaterializedView(BeepStreamConfigFile config, string viewName = "default")
            : this(config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres", viewName) { }

        public NpgsqlMaterializedView(string connectionString, string viewName = "default")
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _viewName = viewName ?? "default";
        }

        public async Task<TValue?> GetAsync(TKey key, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value_json FROM materialized_view WHERE view_name=@vn AND key_json=@k;";
            cmd.Parameters.AddWithValue("@vn", _viewName);
            cmd.Parameters.AddWithValue("@k", JsonSerializer.Serialize(key));
            var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            if (result is null || result is DBNull) return default;
            return JsonSerializer.Deserialize<TValue>((string)result);
        }

        public async IAsyncEnumerable<KeyValuePair<TKey, TValue>> GetAllAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT key_json, value_json FROM materialized_view WHERE view_name=@vn;";
            cmd.Parameters.AddWithValue("@vn", _viewName);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var k = JsonSerializer.Deserialize<TKey>(r.GetString(0))!;
                var v = JsonSerializer.Deserialize<TValue>(r.GetString(1))!;
                yield return new KeyValuePair<TKey, TValue>(k, v);
            }
        }

        public async Task<bool> ContainsAsync(TKey key, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM materialized_view WHERE view_name=@vn AND key_json=@k;";
            cmd.Parameters.AddWithValue("@vn", _viewName);
            cmd.Parameters.AddWithValue("@k", JsonSerializer.Serialize(key));
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false)) > 0;
        }

        public async Task<long> CountAsync(CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM materialized_view WHERE view_name=@vn;";
            cmd.Parameters.AddWithValue("@vn", _viewName);
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false));
        }

        public async Task PutAsync(TKey key, TValue value, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var keyJson = JsonSerializer.Serialize(key);
            var valueJson = JsonSerializer.Serialize(value);

            TValue? oldValue = default;
            bool hadOld = false;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);

            await using (var sel = conn.CreateCommand())
            {
                sel.CommandText = "SELECT value_json FROM materialized_view WHERE view_name=@vn AND key_json=@k;";
                sel.Parameters.AddWithValue("@vn", _viewName); sel.Parameters.AddWithValue("@k", keyJson);
                var existing = await sel.ExecuteScalarAsync(ct).ConfigureAwait(false);
                if (existing is string s) { oldValue = JsonSerializer.Deserialize<TValue>(s); hadOld = true; }
            }

            await using (var ups = conn.CreateCommand())
            {
                ups.CommandText = @"INSERT INTO materialized_view(view_name,key_json,value_json)
                    VALUES(@vn,@k,@v) ON CONFLICT(view_name,key_json) DO UPDATE SET value_json=EXCLUDED.value_json;";
                ups.Parameters.AddWithValue("@vn", _viewName); ups.Parameters.AddWithValue("@k", keyJson);
                ups.Parameters.AddWithValue("@v", valueJson);
                await ups.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                key, hadOld ? oldValue : default, value, IsDelete: false, DateTimeOffset.UtcNow));
        }

        public async Task DeleteAsync(TKey key, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var keyJson = JsonSerializer.Serialize(key);
            TValue? oldValue = default;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);

            await using (var sel = conn.CreateCommand())
            {
                sel.CommandText = "SELECT value_json FROM materialized_view WHERE view_name=@vn AND key_json=@k;";
                sel.Parameters.AddWithValue("@vn", _viewName); sel.Parameters.AddWithValue("@k", keyJson);
                var existing = await sel.ExecuteScalarAsync(ct).ConfigureAwait(false);
                if (existing is string s) oldValue = JsonSerializer.Deserialize<TValue>(s);
            }

            await using (var del = conn.CreateCommand())
            {
                del.CommandText = "DELETE FROM materialized_view WHERE view_name=@vn AND key_json=@k;";
                del.Parameters.AddWithValue("@vn", _viewName); del.Parameters.AddWithValue("@k", keyJson);
                var rows = await del.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                if (rows > 0)
                    OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                        key, oldValue, default, IsDelete: true, DateTimeOffset.UtcNow));
            }
        }

        private Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString);
            return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS materialized_view(
                view_name TEXT NOT NULL, key_json TEXT NOT NULL, value_json TEXT NOT NULL,
                PRIMARY KEY(view_name, key_json));
                CREATE INDEX IF NOT EXISTS IX_mv_viewname ON materialized_view(view_name);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
