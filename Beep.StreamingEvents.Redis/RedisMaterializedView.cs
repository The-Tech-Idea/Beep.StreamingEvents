using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Redis-backed <see cref="IMaterializedView{TKey,TValue}"/>.
    /// Stored as a Redis Hash: key per view name, field = JSON-serialized TKey, value = JSON-serialized TValue.
    /// </summary>
    public sealed class RedisMaterializedView<TKey, TValue> : IMaterializedView<TKey, TValue>
    {
        private readonly IConnectionMultiplexer _mux;
        private readonly string _hashKey;
        private IDatabase Db => _mux.GetDatabase();

        public event EventHandler<MaterializedViewUpdatedArgs<TKey, TValue>>? OnUpdated;

        public RedisMaterializedView(BeepStreamConfigFile config, string viewName = "default")
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379", viewName) { }

        public RedisMaterializedView(string connectionString, string viewName = "default")
        {
            _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));
            _hashKey = $"beep:view:{viewName ?? "default"}";
        }

        public async Task<TValue?> GetAsync(TKey key, CancellationToken ct = default)
        {
            var field = JsonSerializer.Serialize(key);
            var val = await Db.HashGetAsync(_hashKey, field).ConfigureAwait(false);
            if (!val.HasValue) return default;
            return JsonSerializer.Deserialize<TValue>((string)val!);
        }

        public async IAsyncEnumerable<KeyValuePair<TKey, TValue>> GetAllAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            var entries = await Db.HashGetAllAsync(_hashKey).ConfigureAwait(false);
            foreach (var e in entries)
            {
                var k = JsonSerializer.Deserialize<TKey>((string)e.Name!)!;
                var v = JsonSerializer.Deserialize<TValue>((string)e.Value!)!;
                yield return new KeyValuePair<TKey, TValue>(k, v);
            }
        }

        public async Task<bool> ContainsAsync(TKey key, CancellationToken ct = default)
        {
            var field = JsonSerializer.Serialize(key);
            return await Db.HashExistsAsync(_hashKey, field).ConfigureAwait(false);
        }

        public async Task<long> CountAsync(CancellationToken ct = default)
            => await Db.HashLengthAsync(_hashKey).ConfigureAwait(false);

        public async Task PutAsync(TKey key, TValue value, CancellationToken ct = default)
        {
            var field = JsonSerializer.Serialize(key);
            var valueJson = JsonSerializer.Serialize(value);

            TValue? oldValue = default;
            bool hadOld = false;
            var existing = await Db.HashGetAsync(_hashKey, field).ConfigureAwait(false);
            if (existing.HasValue)
            {
                oldValue = JsonSerializer.Deserialize<TValue>((string)existing!);
                hadOld = true;
            }

            await Db.HashSetAsync(_hashKey, field, valueJson).ConfigureAwait(false);
            OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                key, hadOld ? oldValue : default, value, IsDelete: false, DateTimeOffset.UtcNow));
        }

        public async Task DeleteAsync(TKey key, CancellationToken ct = default)
        {
            var field = JsonSerializer.Serialize(key);

            TValue? oldValue = default;
            var existing = await Db.HashGetAsync(_hashKey, field).ConfigureAwait(false);
            if (existing.HasValue)
            {
                oldValue = JsonSerializer.Deserialize<TValue>((string)existing!);
                var deleted = await Db.HashDeleteAsync(_hashKey, field).ConfigureAwait(false);
                if (deleted)
                    OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                        key, oldValue, default, IsDelete: true, DateTimeOffset.UtcNow));
            }
        }
    }
}
