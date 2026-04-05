using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IMaterializedView{TKey,TValue}"/>.
    /// Collection: <c>_materialized_view_{viewName}</c>.
    /// TKey and TValue are serialized as JSON strings via System.Text.Json.
    /// </summary>
    public sealed class LiteDBMaterializedView<TKey, TValue> : IMaterializedView<TKey, TValue>
    {
        private sealed class ViewDoc
        {
            [BsonId]
            public string KeyJson { get; set; } = "";
            public string ValueJson { get; set; } = "";
        }

        private readonly LiteDatabase _db;
        private readonly ILiteCollection<ViewDoc> _col;

        public event EventHandler<MaterializedViewUpdatedArgs<TKey, TValue>>? OnUpdated;

        public LiteDBMaterializedView(BeepStreamConfigFile config, string viewName = "default")
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            _db = new LiteDatabase(connStr);
            _col = _db.GetCollection<ViewDoc>($"_materialized_view_{viewName ?? "default"}");
        }

        public LiteDBMaterializedView(LiteDatabase db, string viewName = "default")
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _col = _db.GetCollection<ViewDoc>($"_materialized_view_{viewName ?? "default"}");
        }

        // ── IMaterializedView ─────────────────────────────────────────────────

        public Task<TValue?> GetAsync(TKey key, CancellationToken cancellationToken = default)
        {
            var keyJson = System.Text.Json.JsonSerializer.Serialize(key);
            var doc = _col.FindById(keyJson);
            if (doc is null)
                return Task.FromResult(default(TValue));
            return Task.FromResult(System.Text.Json.JsonSerializer.Deserialize<TValue>(doc.ValueJson));
        }

        public async IAsyncEnumerable<KeyValuePair<TKey, TValue>> GetAllAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var doc in _col.FindAll())
            {
                var key   = System.Text.Json.JsonSerializer.Deserialize<TKey>(doc.KeyJson)!;
                var value = System.Text.Json.JsonSerializer.Deserialize<TValue>(doc.ValueJson)!;
                yield return new KeyValuePair<TKey, TValue>(key, value);
            }
            await Task.CompletedTask.ConfigureAwait(false);
        }

        public Task<bool> ContainsAsync(TKey key, CancellationToken cancellationToken = default)
        {
            var keyJson = System.Text.Json.JsonSerializer.Serialize(key);
            return Task.FromResult(_col.FindById(keyJson) is not null);
        }

        public Task<long> CountAsync(CancellationToken cancellationToken = default)
            => Task.FromResult((long)_col.Count());

        public Task PutAsync(TKey key, TValue value, CancellationToken cancellationToken = default)
        {
            var keyJson = System.Text.Json.JsonSerializer.Serialize(key);
            var valueJson = System.Text.Json.JsonSerializer.Serialize(value);

            TValue? oldValue = default;
            bool hadOld = false;
            var existing = _col.FindById(keyJson);
            if (existing is not null)
            {
                oldValue = System.Text.Json.JsonSerializer.Deserialize<TValue>(existing.ValueJson);
                hadOld = true;
            }

            _col.Upsert(new ViewDoc { KeyJson = keyJson, ValueJson = valueJson });

            OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                key, hadOld ? oldValue : default, value, IsDelete: false, DateTimeOffset.UtcNow));

            return Task.CompletedTask;
        }

        public Task DeleteAsync(TKey key, CancellationToken cancellationToken = default)
        {
            var keyJson = System.Text.Json.JsonSerializer.Serialize(key);
            var existing = _col.FindById(keyJson);
            if (existing is not null)
            {
                var oldValue = System.Text.Json.JsonSerializer.Deserialize<TValue>(existing.ValueJson);
                _col.Delete(keyJson);
                OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                    key, oldValue, default, IsDelete: true, DateTimeOffset.UtcNow));
            }
            return Task.CompletedTask;
        }
    }
}
