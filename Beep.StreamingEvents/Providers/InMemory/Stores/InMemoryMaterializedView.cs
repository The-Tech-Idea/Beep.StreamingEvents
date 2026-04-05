using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe <see cref="ConcurrentDictionary{TKey,TValue}"/>-backed implementation
    /// of <see cref="IMaterializedView{TKey,TValue}"/>.
    /// </summary>
    public sealed class InMemoryMaterializedView<TKey, TValue> : IMaterializedView<TKey, TValue>
    {
        private readonly ConcurrentDictionary<TKey, TValue> _store;

        public event EventHandler<MaterializedViewUpdatedArgs<TKey, TValue>>? OnUpdated;

        public InMemoryMaterializedView(IEqualityComparer<TKey>? comparer = null)
        {
            _store = comparer is null
                ? new ConcurrentDictionary<TKey, TValue>()
                : new ConcurrentDictionary<TKey, TValue>(comparer);
        }

        // ── Write surface (called by the stream processor pipeline) ──────────

        /// <summary>Upserts a key-value pair and fires <see cref="OnUpdated"/>.</summary>
        public void Put(TKey key, TValue newValue)
        {
            _store.TryGetValue(key, out var old);
            _store[key] = newValue;
            OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                key, old, newValue, IsDelete: false, DateTimeOffset.UtcNow));
        }

        /// <summary>Removes a key and fires <see cref="OnUpdated"/>.</summary>
        public void Delete(TKey key)
        {
            if (_store.TryRemove(key, out var old))
            {
                OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                    key, old, default, IsDelete: true, DateTimeOffset.UtcNow));
            }
        }

        // ── IMaterializedView write surface ───────────────────────────────────

        /// <inheritdoc />
        public Task PutAsync(TKey key, TValue value, CancellationToken cancellationToken = default)
        {
            Put(key, value);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task DeleteAsync(TKey key, CancellationToken cancellationToken = default)
        {
            Delete(key);
            return Task.CompletedTask;
        }

        // ── IMaterializedView read surface ────────────────────────────────────

        public Task<TValue?> GetAsync(TKey key, CancellationToken _ = default)
        {
            _store.TryGetValue(key, out var value);
            return Task.FromResult(value);
        }

        public async IAsyncEnumerable<KeyValuePair<TKey, TValue>> GetAllAsync(
            [EnumeratorCancellation] CancellationToken _ = default)
        {
            foreach (var kvp in _store)
                yield return kvp;
        }

        public Task<bool> ContainsAsync(TKey key, CancellationToken _ = default)
            => Task.FromResult(_store.ContainsKey(key));

        public Task<long> CountAsync(CancellationToken _ = default)
            => Task.FromResult((long)_store.Count);
    }
}
