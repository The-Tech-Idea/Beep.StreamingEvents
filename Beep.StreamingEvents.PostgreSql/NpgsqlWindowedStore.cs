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
    /// PostgreSQL-backed <see cref="IWindowedStore{TKey,TValue}"/>.
    /// Table: <c>windowed_store</c> with UPSERT and event-count tracking.
    /// </summary>
    public sealed class NpgsqlWindowedStore<TKey, TValue> : IWindowedStore<TKey, TValue>
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlWindowedStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres") { }

        public NpgsqlWindowedStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task PutAsync(WindowedKey<TKey> key, TValue value, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var keyJson = JsonSerializer.Serialize(key.Key);
            var valueJson = JsonSerializer.Serialize(value);
            var start = key.WindowStart.ToString("O");
            var end = key.WindowEnd.ToString("O");
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO windowed_store(key_json,window_start,window_end,value_json,event_count,last_updated)
                VALUES(@k,@ws,@we,@v,1,@lu)
                ON CONFLICT(key_json,window_start,window_end) DO UPDATE SET
                    value_json=EXCLUDED.value_json,
                    event_count=windowed_store.event_count+1,
                    last_updated=EXCLUDED.last_updated;";
            cmd.Parameters.AddWithValue("@k", keyJson); cmd.Parameters.AddWithValue("@ws", start);
            cmd.Parameters.AddWithValue("@we", end); cmd.Parameters.AddWithValue("@v", valueJson);
            cmd.Parameters.AddWithValue("@lu", DateTimeOffset.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<TValue?> GetAsync(WindowedKey<TKey> key, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value_json FROM windowed_store WHERE key_json=@k AND window_start=@ws AND window_end=@we;";
            cmd.Parameters.AddWithValue("@k", JsonSerializer.Serialize(key.Key));
            cmd.Parameters.AddWithValue("@ws", key.WindowStart.ToString("O"));
            cmd.Parameters.AddWithValue("@we", key.WindowEnd.ToString("O"));
            var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            if (result is null || result is DBNull) return default;
            return JsonSerializer.Deserialize<TValue>((string)result);
        }

        public async IAsyncEnumerable<WindowedEntry<TKey, TValue>> FetchRangeAsync(
            TKey key, DateTimeOffset from, DateTimeOffset to,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT key_json,window_start,window_end,value_json,event_count,last_updated
                FROM windowed_store WHERE key_json=@k AND window_start>=@f AND window_end<=@t ORDER BY window_start;";
            cmd.Parameters.AddWithValue("@k", JsonSerializer.Serialize(key));
            cmd.Parameters.AddWithValue("@f", from.ToString("O"));
            cmd.Parameters.AddWithValue("@t", to.ToString("O"));
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var wk = new WindowedKey<TKey>(
                    JsonSerializer.Deserialize<TKey>(r.GetString(0))!,
                    DateTimeOffset.Parse(r.GetString(1)),
                    DateTimeOffset.Parse(r.GetString(2)));
                yield return new WindowedEntry<TKey, TValue>(
                    wk, JsonSerializer.Deserialize<TValue>(r.GetString(3))!,
                    r.GetInt64(4), DateTimeOffset.Parse(r.GetString(5)));
            }
        }

        public async Task<int> ExpireOldWindowsAsync(DateTimeOffset before, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM windowed_store WHERE window_start < @b;";
            cmd.Parameters.AddWithValue("@b", before.ToString("O"));
            return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<long> CountAsync(CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM windowed_store;";
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false));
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
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS windowed_store(
                key_json TEXT NOT NULL, window_start TEXT NOT NULL, window_end TEXT NOT NULL,
                value_json TEXT NOT NULL, event_count BIGINT NOT NULL DEFAULT 1,
                last_updated TEXT NOT NULL,
                PRIMARY KEY(key_json,window_start,window_end));
                CREATE INDEX IF NOT EXISTS IX_wnd_start ON windowed_store(window_start);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
