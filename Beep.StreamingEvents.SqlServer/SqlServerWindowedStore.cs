using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQL Server-backed <see cref="IWindowedStore{TKey,TValue}"/>.
    /// Table: <c>windowed_store</c> with MERGE-based UPSERT and event-count tracking.
    /// </summary>
    public sealed class SqlServerWindowedStore<TKey, TValue> : IWindowedStore<TKey, TValue>
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerWindowedStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true") { }

        public SqlServerWindowedStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task PutAsync(WindowedKey<TKey> key, TValue value, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var keyJson = JsonSerializer.Serialize(key.Key);
            var valueJson = JsonSerializer.Serialize(value);
            var start = key.WindowStart.ToString("O");
            var end = key.WindowEnd.ToString("O");
            var now = DateTimeOffset.UtcNow.ToString("O");
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"MERGE windowed_store AS t
                USING(VALUES(@k,@ws,@we,@v,@lu)) AS s(key_json,window_start,window_end,value_json,last_updated)
                ON t.key_json=s.key_json AND t.window_start=s.window_start AND t.window_end=s.window_end
                WHEN MATCHED THEN UPDATE SET value_json=s.value_json,event_count=t.event_count+1,last_updated=s.last_updated
                WHEN NOT MATCHED THEN INSERT(key_json,window_start,window_end,value_json,event_count,last_updated)
                    VALUES(s.key_json,s.window_start,s.window_end,s.value_json,1,s.last_updated);";
            cmd.Parameters.AddWithValue("@k", keyJson); cmd.Parameters.AddWithValue("@ws", start);
            cmd.Parameters.AddWithValue("@we", end); cmd.Parameters.AddWithValue("@v", valueJson);
            cmd.Parameters.AddWithValue("@lu", now);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<TValue?> GetAsync(WindowedKey<TKey> key, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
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
            await using var conn = OpenConnection();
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
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM windowed_store WHERE window_start < @b;";
            cmd.Parameters.AddWithValue("@b", before.ToString("O"));
            return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<long> CountAsync(CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM windowed_store;";
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false));
        }

        private SqlConnection OpenConnection()
        {
            var c = new SqlConnection(_connectionString);
            c.Open();
            return c;
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'windowed_store',N'U') IS NULL
                CREATE TABLE windowed_store (
                    key_json NVARCHAR(500) NOT NULL, window_start NVARCHAR(50) NOT NULL,
                    window_end NVARCHAR(50) NOT NULL, value_json NVARCHAR(MAX) NOT NULL,
                    event_count BIGINT NOT NULL DEFAULT 1, last_updated NVARCHAR(50) NOT NULL,
                    CONSTRAINT PK_windowed_store PRIMARY KEY(key_json,window_start,window_end));
                IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_ws_start')
                    CREATE INDEX IX_ws_start ON windowed_store(window_start);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
