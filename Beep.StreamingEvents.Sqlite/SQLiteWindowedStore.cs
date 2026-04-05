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
    /// SQLite-backed <see cref="IWindowedStore{TKey,TValue}"/>.
    /// Table: <c>windowed_store</c> with composite key (key_json, window_start, window_end).
    /// </summary>
    public sealed class SQLiteWindowedStore<TKey, TValue> : IWindowedStore<TKey, TValue>
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteWindowedStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteWindowedStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── IWindowedStore ────────────────────────────────────────────────────

        public async Task PutAsync(WindowedKey<TKey> key, TValue value, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var keyJson = JsonSerializer.Serialize(key.Key);
            var valueJson = JsonSerializer.Serialize(value);
            var start = key.WindowStart.ToString("O");
            var end = key.WindowEnd.ToString("O");

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO windowed_store (key_json, window_start, window_end, value_json, event_count, last_updated)
                VALUES (@k, @ws, @we, @v, 1, @lu)
                ON CONFLICT(key_json, window_start, window_end)
                DO UPDATE SET value_json   = excluded.value_json,
                              event_count  = windowed_store.event_count + 1,
                              last_updated = excluded.last_updated";
            cmd.Parameters.AddWithValue("@k", keyJson);
            cmd.Parameters.AddWithValue("@ws", start);
            cmd.Parameters.AddWithValue("@we", end);
            cmd.Parameters.AddWithValue("@v", valueJson);
            cmd.Parameters.AddWithValue("@lu", DateTimeOffset.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<TValue?> GetAsync(WindowedKey<TKey> key, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT value_json FROM windowed_store
                WHERE key_json = @k AND window_start = @ws AND window_end = @we";
            cmd.Parameters.AddWithValue("@k", JsonSerializer.Serialize(key.Key));
            cmd.Parameters.AddWithValue("@ws", key.WindowStart.ToString("O"));
            cmd.Parameters.AddWithValue("@we", key.WindowEnd.ToString("O"));
            var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (result is null || result is DBNull)
                return default;
            return JsonSerializer.Deserialize<TValue>((string)result);
        }

        public async IAsyncEnumerable<WindowedEntry<TKey, TValue>> FetchRangeAsync(
            TKey key,
            DateTimeOffset from,
            DateTimeOffset to,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT key_json, window_start, window_end, value_json, event_count, last_updated
                FROM   windowed_store
                WHERE  key_json = @k AND window_start >= @f AND window_end <= @t
                ORDER  BY window_start";
            cmd.Parameters.AddWithValue("@k", JsonSerializer.Serialize(key));
            cmd.Parameters.AddWithValue("@f", from.ToString("O"));
            cmd.Parameters.AddWithValue("@t", to.ToString("O"));
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var wk = new WindowedKey<TKey>(
                    JsonSerializer.Deserialize<TKey>(reader.GetString(0))!,
                    DateTimeOffset.Parse(reader.GetString(1)),
                    DateTimeOffset.Parse(reader.GetString(2)));
                var val = JsonSerializer.Deserialize<TValue>(reader.GetString(3))!;
                yield return new WindowedEntry<TKey, TValue>(
                    wk, val, reader.GetInt64(4), DateTimeOffset.Parse(reader.GetString(5)));
            }
        }

        public async Task<int> ExpireOldWindowsAsync(DateTimeOffset before, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM windowed_store WHERE window_start < @b";
            cmd.Parameters.AddWithValue("@b", before.ToString("O"));
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<long> CountAsync(CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM windowed_store";
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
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
                CREATE TABLE IF NOT EXISTS windowed_store (
                    key_json      TEXT    NOT NULL,
                    window_start  TEXT    NOT NULL,
                    window_end    TEXT    NOT NULL,
                    value_json    TEXT    NOT NULL,
                    event_count   INTEGER NOT NULL DEFAULT 1,
                    last_updated  TEXT    NOT NULL,
                    PRIMARY KEY (key_json, window_start, window_end)
                );
                CREATE INDEX IF NOT EXISTS idx_ws_window_start ON windowed_store(window_start);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
