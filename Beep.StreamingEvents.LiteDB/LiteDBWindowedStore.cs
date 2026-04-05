using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IWindowedStore{TKey,TValue}"/>.
    /// Collection: <c>_windowed_store</c>.
    /// TKey and TValue are serialized as JSON strings via System.Text.Json.
    /// </summary>
    public sealed class LiteDBWindowedStore<TKey, TValue> : IWindowedStore<TKey, TValue>
    {
        private sealed class WindowDoc
        {
            [BsonId]
            public string CompositeKey { get; set; } = "";
            public string KeyJson { get; set; } = "";
            public string WindowStart { get; set; } = "";
            public string WindowEnd { get; set; } = "";
            public string ValueJson { get; set; } = "";
            public long EventCount { get; set; }
            public string LastUpdated { get; set; } = "";
        }

        private readonly LiteDatabase _db;
        private readonly ILiteCollection<WindowDoc> _col;

        public LiteDBWindowedStore(BeepStreamConfigFile config)
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            _db = new LiteDatabase(connStr);
            _col = _db.GetCollection<WindowDoc>("_windowed_store");
            _col.EnsureIndex(x => x.KeyJson);
            _col.EnsureIndex(x => x.WindowStart);
        }

        public LiteDBWindowedStore(LiteDatabase db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _col = _db.GetCollection<WindowDoc>("_windowed_store");
            _col.EnsureIndex(x => x.KeyJson);
            _col.EnsureIndex(x => x.WindowStart);
        }

        private static string MakeCompositeKey(string keyJson, string start, string end)
            => $"{keyJson}|{start}|{end}";

        // ── IWindowedStore ────────────────────────────────────────────────────

        public Task PutAsync(WindowedKey<TKey> key, TValue value, CancellationToken cancellationToken = default)
        {
            var keyJson = System.Text.Json.JsonSerializer.Serialize(key.Key);
            var start = key.WindowStart.ToString("O");
            var end = key.WindowEnd.ToString("O");
            var compositeKey = MakeCompositeKey(keyJson, start, end);

            var existing = _col.FindById(compositeKey);
            if (existing is not null)
            {
                existing.ValueJson = System.Text.Json.JsonSerializer.Serialize(value);
                existing.EventCount++;
                existing.LastUpdated = DateTimeOffset.UtcNow.ToString("O");
                _col.Update(existing);
            }
            else
            {
                _col.Insert(new WindowDoc
                {
                    CompositeKey = compositeKey,
                    KeyJson      = keyJson,
                    WindowStart  = start,
                    WindowEnd    = end,
                    ValueJson    = System.Text.Json.JsonSerializer.Serialize(value),
                    EventCount   = 1,
                    LastUpdated  = DateTimeOffset.UtcNow.ToString("O")
                });
            }

            return Task.CompletedTask;
        }

        public Task<TValue?> GetAsync(WindowedKey<TKey> key, CancellationToken cancellationToken = default)
        {
            var keyJson = System.Text.Json.JsonSerializer.Serialize(key.Key);
            var compositeKey = MakeCompositeKey(keyJson, key.WindowStart.ToString("O"), key.WindowEnd.ToString("O"));
            var doc = _col.FindById(compositeKey);
            if (doc is null)
                return Task.FromResult(default(TValue));
            return Task.FromResult(System.Text.Json.JsonSerializer.Deserialize<TValue>(doc.ValueJson));
        }

        public async IAsyncEnumerable<WindowedEntry<TKey, TValue>> FetchRangeAsync(
            TKey key,
            DateTimeOffset from,
            DateTimeOffset to,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var keyJson = System.Text.Json.JsonSerializer.Serialize(key);
            var fromStr = from.ToString("O");
            var toStr = to.ToString("O");

            var matches = _col.Find(d => d.KeyJson == keyJson)
                .Where(d => string.Compare(d.WindowStart, fromStr, StringComparison.Ordinal) >= 0
                         && string.Compare(d.WindowEnd, toStr, StringComparison.Ordinal) <= 0)
                .OrderBy(d => d.WindowStart);

            foreach (var doc in matches)
            {
                var wk = new WindowedKey<TKey>(
                    System.Text.Json.JsonSerializer.Deserialize<TKey>(doc.KeyJson)!,
                    DateTimeOffset.Parse(doc.WindowStart),
                    DateTimeOffset.Parse(doc.WindowEnd));
                var val = System.Text.Json.JsonSerializer.Deserialize<TValue>(doc.ValueJson)!;
                yield return new WindowedEntry<TKey, TValue>(
                    wk, val, doc.EventCount, DateTimeOffset.Parse(doc.LastUpdated));
            }

            await Task.CompletedTask.ConfigureAwait(false);
        }

        public Task<int> ExpireOldWindowsAsync(DateTimeOffset before, CancellationToken cancellationToken = default)
        {
            var beforeStr = before.ToString("O");
            var count = _col.DeleteMany(d => d.WindowStart.CompareTo(beforeStr) < 0);
            return Task.FromResult(count);
        }

        public Task<long> CountAsync(CancellationToken cancellationToken = default)
            => Task.FromResult((long)_col.Count());
    }
}
