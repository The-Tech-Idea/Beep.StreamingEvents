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
    /// SQLite-backed <see cref="IMaterializedView{TKey,TValue}"/>.
    /// Table: <c>materialized_view</c> with UPSERT semantics.
    /// TKey and TValue are serialized as JSON strings.
    /// </summary>
    public sealed class SQLiteMaterializedView<TKey, TValue> : IMaterializedView<TKey, TValue>
    {
        private readonly string _connectionString;
        private readonly string _viewName;
        private bool _initialized;

        public event EventHandler<MaterializedViewUpdatedArgs<TKey, TValue>>? OnUpdated;

        public SQLiteMaterializedView(BeepStreamConfigFile config, string viewName = "default")
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
            _viewName = viewName ?? "default";
        }

        public SQLiteMaterializedView(string connectionString, string viewName = "default")
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _viewName = viewName ?? "default";
        }

        // ── IMaterializedView ─────────────────────────────────────────────────

        public async Task<TValue?> GetAsync(TKey key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value_json FROM materialized_view WHERE view_name = @vn AND key_json = @k";
            cmd.Parameters.AddWithValue("@vn", _viewName);
            cmd.Parameters.AddWithValue("@k", JsonSerializer.Serialize(key));
            var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (result is null || result is DBNull)
                return default;
            return JsonSerializer.Deserialize<TValue>((string)result);
        }

        public async IAsyncEnumerable<KeyValuePair<TKey, TValue>> GetAllAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT key_json, value_json FROM materialized_view WHERE view_name = @vn";
            cmd.Parameters.AddWithValue("@vn", _viewName);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var key   = JsonSerializer.Deserialize<TKey>(reader.GetString(0))!;
                var value = JsonSerializer.Deserialize<TValue>(reader.GetString(1))!;
                yield return new KeyValuePair<TKey, TValue>(key, value);
            }
        }

        public async Task<bool> ContainsAsync(TKey key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM materialized_view WHERE view_name = @vn AND key_json = @k";
            cmd.Parameters.AddWithValue("@vn", _viewName);
            cmd.Parameters.AddWithValue("@k", JsonSerializer.Serialize(key));
            var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
            return count > 0;
        }

        public async Task<long> CountAsync(CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM materialized_view WHERE view_name = @vn";
            cmd.Parameters.AddWithValue("@vn", _viewName);
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
        }

        public async Task PutAsync(TKey key, TValue value, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var keyJson = JsonSerializer.Serialize(key);
            var valueJson = JsonSerializer.Serialize(value);

            TValue? oldValue = default;
            bool hadOld = false;

            using var conn = OpenConnection();

            // Read old value for event
            using (var selCmd = conn.CreateCommand())
            {
                selCmd.CommandText = "SELECT value_json FROM materialized_view WHERE view_name = @vn AND key_json = @k";
                selCmd.Parameters.AddWithValue("@vn", _viewName);
                selCmd.Parameters.AddWithValue("@k", keyJson);
                var existing = await selCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                if (existing is string s)
                {
                    oldValue = JsonSerializer.Deserialize<TValue>(s);
                    hadOld = true;
                }
            }

            using (var upsCmd = conn.CreateCommand())
            {
                upsCmd.CommandText = @"
                    INSERT INTO materialized_view (view_name, key_json, value_json)
                    VALUES (@vn, @k, @v)
                    ON CONFLICT(view_name, key_json) DO UPDATE SET value_json = excluded.value_json";
                upsCmd.Parameters.AddWithValue("@vn", _viewName);
                upsCmd.Parameters.AddWithValue("@k", keyJson);
                upsCmd.Parameters.AddWithValue("@v", valueJson);
                await upsCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                key, hadOld ? oldValue : default, value, IsDelete: false, DateTimeOffset.UtcNow));
        }

        public async Task DeleteAsync(TKey key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var keyJson = JsonSerializer.Serialize(key);

            TValue? oldValue = default;

            using var conn = OpenConnection();

            using (var selCmd = conn.CreateCommand())
            {
                selCmd.CommandText = "SELECT value_json FROM materialized_view WHERE view_name = @vn AND key_json = @k";
                selCmd.Parameters.AddWithValue("@vn", _viewName);
                selCmd.Parameters.AddWithValue("@k", keyJson);
                var existing = await selCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                if (existing is string s)
                    oldValue = JsonSerializer.Deserialize<TValue>(s);
            }

            using (var delCmd = conn.CreateCommand())
            {
                delCmd.CommandText = "DELETE FROM materialized_view WHERE view_name = @vn AND key_json = @k";
                delCmd.Parameters.AddWithValue("@vn", _viewName);
                delCmd.Parameters.AddWithValue("@k", keyJson);
                var rows = await delCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                if (rows > 0)
                {
                    OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                        key, oldValue, default, IsDelete: true, DateTimeOffset.UtcNow));
                }
            }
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
                CREATE TABLE IF NOT EXISTS materialized_view (
                    view_name  TEXT NOT NULL,
                    key_json   TEXT NOT NULL,
                    value_json TEXT NOT NULL,
                    PRIMARY KEY (view_name, key_json)
                );";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
