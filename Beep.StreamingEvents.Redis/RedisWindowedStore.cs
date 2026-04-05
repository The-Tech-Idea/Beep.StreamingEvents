using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Redis-backed <see cref="IWindowedStore{TKey,TValue}"/>.
    /// Per-key sorted set (score=window_start_ticks) + Hash for data storage.
    /// </summary>
    public sealed class RedisWindowedStore<TKey, TValue> : IWindowedStore<TKey, TValue>
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        private sealed record WndData(string ValueJson, long EventCount, string LastUpdated);

        private static string ToB64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        private static string DataKey(string kj64) => $"beep:wnd:h:{kj64}";
        private static string IdxKey(string kj64)  => $"beep:wnd:s:{kj64}";
        private static string FieldId(DateTimeOffset ws, DateTimeOffset we) => $"{ws.UtcTicks}|{we.UtcTicks}";

        public RedisWindowedStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisWindowedStore(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task PutAsync(WindowedKey<TKey> key, TValue value, CancellationToken ct = default)
        {
            var kj = JsonSerializer.Serialize(key.Key);
            var kj64 = ToB64(kj);
            var field = FieldId(key.WindowStart, key.WindowEnd);
            var dataKey = DataKey(kj64);
            var idxKey = IdxKey(kj64);

            var existing = await Db.HashGetAsync(dataKey, field).ConfigureAwait(false);
            WndData wd;
            if (existing.HasValue)
            {
                var old = JsonSerializer.Deserialize<WndData>((string)existing!)!;
                wd = old with { ValueJson = JsonSerializer.Serialize(value), EventCount = old.EventCount + 1,
                    LastUpdated = DateTimeOffset.UtcNow.ToString("O") };
            }
            else
            {
                wd = new WndData(JsonSerializer.Serialize(value), 1, DateTimeOffset.UtcNow.ToString("O"));
                await Db.SortedSetAddAsync(idxKey, field, key.WindowStart.UtcTicks).ConfigureAwait(false);
            }
            await Db.HashSetAsync(dataKey, field, JsonSerializer.Serialize(wd)).ConfigureAwait(false);
        }

        public async Task<TValue?> GetAsync(WindowedKey<TKey> key, CancellationToken ct = default)
        {
            var kj64 = ToB64(JsonSerializer.Serialize(key.Key));
            var field = FieldId(key.WindowStart, key.WindowEnd);
            var val = await Db.HashGetAsync(DataKey(kj64), field).ConfigureAwait(false);
            if (!val.HasValue) return default;
            var wd = JsonSerializer.Deserialize<WndData>((string)val!)!;
            return JsonSerializer.Deserialize<TValue>(wd.ValueJson);
        }

        public async IAsyncEnumerable<WindowedEntry<TKey, TValue>> FetchRangeAsync(
            TKey key, DateTimeOffset from, DateTimeOffset to,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            var kj = JsonSerializer.Serialize(key);
            var kj64 = ToB64(kj);
            var fields = await Db.SortedSetRangeByScoreAsync(IdxKey(kj64), from.UtcTicks, to.UtcTicks).ConfigureAwait(false);
            var parsedKey = JsonSerializer.Deserialize<TKey>(kj)!;

            foreach (var f in fields)
            {
                var fieldStr = (string)f!;
                var parts = fieldStr.Split('|');
                if (parts.Length < 2 || !long.TryParse(parts[0], out var wsTicks) || !long.TryParse(parts[1], out var weTicks))
                    continue;

                var val = await Db.HashGetAsync(DataKey(kj64), fieldStr).ConfigureAwait(false);
                if (!val.HasValue) continue;

                var wd = JsonSerializer.Deserialize<WndData>((string)val!)!;
                var ws = new DateTimeOffset(wsTicks, TimeSpan.Zero);
                var we = new DateTimeOffset(weTicks, TimeSpan.Zero);
                yield return new WindowedEntry<TKey, TValue>(
                    new WindowedKey<TKey>(parsedKey, ws, we),
                    JsonSerializer.Deserialize<TValue>(wd.ValueJson)!,
                    wd.EventCount,
                    DateTimeOffset.Parse(wd.LastUpdated));
            }
        }

        public async Task<int> ExpireOldWindowsAsync(DateTimeOffset before, CancellationToken ct = default)
        {
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            int deleted = 0;
            foreach (var idxKey in server.Keys(pattern: "beep:wnd:s:*"))
            {
                var keyStr = (string)idxKey;
                var kj64 = keyStr["beep:wnd:s:".Length..];
                var dataKey = DataKey(kj64);
                var expired = await Db.SortedSetRangeByScoreAsync(idxKey, double.NegativeInfinity, before.UtcTicks - 1)
                    .ConfigureAwait(false);
                foreach (var f in expired)
                {
                    await Db.HashDeleteAsync(dataKey, (string)f!).ConfigureAwait(false);
                    await Db.SortedSetRemoveAsync(idxKey, f).ConfigureAwait(false);
                    deleted++;
                }
            }
            return deleted;
        }

        public async Task<long> CountAsync(CancellationToken ct = default)
        {
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            long total = 0;
            foreach (var key in server.Keys(pattern: "beep:wnd:h:*"))
                total += await Db.HashLengthAsync(key).ConfigureAwait(false);
            return total;
        }
    }
}
