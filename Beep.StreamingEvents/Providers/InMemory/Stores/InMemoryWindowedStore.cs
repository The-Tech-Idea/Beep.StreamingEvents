using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe in-memory implementation of <see cref="IWindowedStore{TKey,TValue}"/>.
    /// Suitable for unit tests and single-process deployments.
    /// </summary>
    public sealed class InMemoryWindowedStore<TKey, TValue> : IWindowedStore<TKey, TValue>
    {
        private readonly ConcurrentDictionary<string, WindowedEntry<TKey, TValue>> _store = new();

        private static string MakeKey(WindowedKey<TKey> wk)
            => $"{wk.Key}|{wk.WindowStart.Ticks}|{wk.WindowEnd.Ticks}";

        public Task PutAsync(WindowedKey<TKey> key, TValue value, CancellationToken ct = default)
        {
            _store.AddOrUpdate(
                MakeKey(key),
                k  => new WindowedEntry<TKey, TValue>(key, value, 1, DateTimeOffset.UtcNow),
                (k, old) => old with { Value = value, EventCount = old.EventCount + 1, LastUpdated = DateTimeOffset.UtcNow });
            return Task.CompletedTask;
        }

        public Task<TValue?> GetAsync(WindowedKey<TKey> key, CancellationToken ct = default)
        {
            _store.TryGetValue(MakeKey(key), out var entry);
            return Task.FromResult(entry is null ? default : entry.Value);
        }

        public async IAsyncEnumerable<WindowedEntry<TKey, TValue>> FetchRangeAsync(
            TKey           key,
            DateTimeOffset from,
            DateTimeOffset to,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            foreach (var entry in _store.Values
                         .Where(e => EqualityComparer<TKey>.Default.Equals(e.WindowedKey.Key, key)
                                     && e.WindowedKey.WindowStart >= from
                                     && e.WindowedKey.WindowEnd   <= to))
            {
                yield return entry;
            }
        }

        public Task<int> ExpireOldWindowsAsync(DateTimeOffset before, CancellationToken ct = default)
        {
            int count = 0;
            foreach (var kvp in _store.ToArray())
            {
                if (kvp.Value.WindowedKey.WindowStart < before)
                {
                    _store.TryRemove(kvp.Key, out _);
                    count++;
                }
            }
            return Task.FromResult(count);
        }

        public Task<long> CountAsync(CancellationToken ct = default)
            => Task.FromResult((long)_store.Count);
    }
}
