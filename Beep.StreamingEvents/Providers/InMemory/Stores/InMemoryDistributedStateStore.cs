using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Single-process (in-memory) implementation of <see cref="IDistributedStreamStateStore{T}"/>.
    /// Supports optimistic concurrency, per-key change notifications, and lazy TTL expiry.
    /// Suitable for testing and single-instance deployments.
    /// </summary>
    public sealed class InMemoryDistributedStateStore<T> : IDistributedStreamStateStore<T>
    {
        private sealed class Slot
        {
            // Interlocked version counter (starts at 1 after first write)
            public long Version;
            public T Value;
            public DateTimeOffset UpdatedAt;
            public DateTimeOffset? ExpiresAt;

            // Fan-out change watchers; key = arbitrary watcher ID
            public readonly ConcurrentDictionary<Guid, Channel<StateStoreEntry<T>>> Watchers = new();
        }

        private readonly ConcurrentDictionary<string, Slot> _store = new(StringComparer.Ordinal);
        private readonly StreamStateStoreOptions _options;

        public InMemoryDistributedStateStore(StreamStateStoreOptions options = null)
        {
            _options = options ?? new StreamStateStoreOptions();
        }

        // ── Helpers ────────────────────────────────────────────────────────────

        private string Prefix(string key) =>
            string.IsNullOrEmpty(_options.KeyPrefix) ? key : $"{_options.KeyPrefix}:{key}";

        private StateStoreEntry<T> ToEntry(string key, Slot slot) => new()
        {
            Key       = key,
            Value     = slot.Value,
            Version   = slot.Version,
            UpdatedAt = slot.UpdatedAt,
            ExpiresAt = slot.ExpiresAt
        };

        private DateTimeOffset? CalcExpiry(TimeSpan? ttl)
        {
            var effective = ttl ?? _options.DefaultTtl;
            return effective.HasValue ? DateTimeOffset.UtcNow.Add(effective.Value) : null;
        }

        private void Broadcast(string rawKey, Slot slot)
        {
            var entry = ToEntry(rawKey, slot);
            foreach (var ch in slot.Watchers.Values)
                ch.Writer.TryWrite(entry);
        }

        // ── IDistributedStreamStateStore<T> ───────────────────────────────────

        public Task<StateStoreEntry<T>> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            if (_store.TryGetValue(pk, out var slot) && !ToEntry(pk, slot).IsExpired)
                return Task.FromResult(ToEntry(pk, slot));
            return Task.FromResult<StateStoreEntry<T>>(null);
        }

        public Task<StateStoreEntry<T>> SetAsync(
            string key,
            T value,
            TimeSpan? ttl = null,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var now = DateTimeOffset.UtcNow;
            var expiry = CalcExpiry(ttl);

            var slot = _store.AddOrUpdate(
                pk,
                _ =>
                {
                    var s = new Slot { Value = value, UpdatedAt = now, ExpiresAt = expiry };
                    Interlocked.Increment(ref s.Version); // version = 1 on first write
                    return s;
                },
                (_, existing) =>
                {
                    existing.Value     = value;
                    existing.UpdatedAt = now;
                    existing.ExpiresAt = expiry;
                    Interlocked.Increment(ref existing.Version);
                    return existing;
                });

            Broadcast(pk, slot);
            return Task.FromResult(ToEntry(pk, slot));
        }

        public Task<StateStoreEntry<T>> SetIfVersionAsync(
            string key,
            T value,
            long expectedVersion,
            TimeSpan? ttl = null,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var now = DateTimeOffset.UtcNow;
            var expiry = CalcExpiry(ttl);

            if (expectedVersion == 0)
            {
                // Insert-if-absent semantics
                var newSlot = new Slot { Value = value, UpdatedAt = now, ExpiresAt = expiry };
                Interlocked.Increment(ref newSlot.Version);

                if (_store.TryAdd(pk, newSlot))
                {
                    Broadcast(pk, newSlot);
                    return Task.FromResult(ToEntry(pk, newSlot));
                }

                // Key exists — check if it is expired (counts as absent)
                if (_store.TryGetValue(pk, out var existing)
                    && existing.ExpiresAt.HasValue && DateTimeOffset.UtcNow > existing.ExpiresAt.Value)
                {
                    existing.Value     = value;
                    existing.UpdatedAt = now;
                    existing.ExpiresAt = expiry;
                    Interlocked.Exchange(ref existing.Version, 1);
                    Broadcast(pk, existing);
                    return Task.FromResult(ToEntry(pk, existing));
                }

                throw new OptimisticConcurrencyException(key, expectedVersion,
                    _store.TryGetValue(pk, out var cur) ? cur.Version : -1);
            }

            // Normal CAS on existing entry
            if (!_store.TryGetValue(pk, out var slot))
                throw new OptimisticConcurrencyException(key, expectedVersion, 0);

            if (slot.Version != expectedVersion)
                throw new OptimisticConcurrencyException(key, expectedVersion, slot.Version);

            slot.Value     = value;
            slot.UpdatedAt = now;
            slot.ExpiresAt = expiry;
            Interlocked.Increment(ref slot.Version);
            Broadcast(pk, slot);
            return Task.FromResult(ToEntry(pk, slot));
        }

        public Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var removed = _store.TryRemove(pk, out var slot);
            if (removed)
                foreach (var ch in slot.Watchers.Values)
                    ch.Writer.TryComplete(); // null-sentinel via channel completion
            return Task.FromResult(removed);
        }

        public Task<bool> DeleteIfVersionAsync(
            string key,
            long expectedVersion,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            if (!_store.TryGetValue(pk, out var slot) || slot.Version != expectedVersion)
                return Task.FromResult(false);

            var removed = _store.TryRemove(pk, out _);
            if (removed)
                foreach (var ch in slot.Watchers.Values)
                    ch.Writer.TryComplete();
            return Task.FromResult(removed);
        }

        public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var found = _store.TryGetValue(pk, out var slot)
                        && !ToEntry(pk, slot).IsExpired;
            return Task.FromResult(found);
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> ScanAsync(
            string prefix,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var pk = Prefix(prefix);
            foreach (var kv in _store)
            {
                if (cancellationToken.IsCancellationRequested) yield break;
                if (!kv.Key.StartsWith(pk, StringComparison.Ordinal)) continue;
                var entry = ToEntry(kv.Key, kv.Value);
                if (!entry.IsExpired)
                    yield return entry;
            }
            await Task.CompletedTask.ConfigureAwait(false);
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> WatchAsync(
            string key,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var watcherId = Guid.NewGuid();
            var channel = Channel.CreateUnbounded<StateStoreEntry<T>>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });

            // Register watcher on the slot (create slot if absent)
            var slot = _store.GetOrAdd(pk, _ => new Slot());
            slot.Watchers[watcherId] = channel;

            try
            {
                await foreach (var entry in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                    yield return entry;
            }
            finally
            {
                slot.Watchers.TryRemove(watcherId, out _);
                channel.Writer.TryComplete();
            }
        }
    }
}
