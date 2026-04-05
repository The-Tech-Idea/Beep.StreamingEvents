using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// In-memory idempotency store backed by <see cref="ConcurrentDictionary{TKey,TValue}"/>.
    /// Suitable for single-node use or unit testing.
    /// Replace with a Redis or Database-backed implementation in distributed deployments.
    /// </summary>
    public sealed class InMemoryIdempotencyStore : IIdempotencyStore
    {
        private readonly ConcurrentDictionary<string, IdempotencyRecord> _store = new();

        public Task<bool> TryClaimAsync(string key, TimeSpan window, CancellationToken cancellationToken = default)
        {
            var record = new IdempotencyRecord
            {
                IdempotencyKey = key,
                ClaimedAt      = DateTime.UtcNow,
                ExpiresAt      = DateTime.UtcNow + window,
                Status         = "Claimed"
            };

            bool added = _store.TryAdd(key, record);

            if (!added)
            {
                // Check expiry — claim expired keys as fresh
                if (_store.TryGetValue(key, out var existing) && existing.ExpiresAt < DateTime.UtcNow)
                {
                    _store[key] = record;
                    return Task.FromResult(true);
                }
                return Task.FromResult(false);
            }

            return Task.FromResult(true);
        }

        public Task ReleaseAsync(string key, CancellationToken cancellationToken = default)
        {
            _store.TryRemove(key, out _);
            return Task.CompletedTask;
        }

        public Task<bool> IsSeenAsync(string key, CancellationToken cancellationToken = default)
        {
            if (_store.TryGetValue(key, out var record))
                return Task.FromResult(record.ExpiresAt > DateTime.UtcNow);
            return Task.FromResult(false);
        }

        /// <summary>Evicts all expired entries (call periodically to prevent memory growth).</summary>
        public void EvictExpired()
        {
            var expired = _store.Where(kv => kv.Value.ExpiresAt < DateTime.UtcNow).Select(kv => kv.Key).ToList();
            foreach (var key in expired) _store.TryRemove(key, out _);
        }
    }

    /// <summary>
    /// In-memory dead-letter writer suitable for testing and single-node deployments.
    /// </summary>
    public sealed class InMemoryDeadLetterWriter : IDeadLetterWriter
    {
        private readonly ConcurrentDictionary<string, DeadLetterRecord> _store = new();
        private readonly Func<DeadLetterRecord, CancellationToken, Task> _replayCallback;

        public InMemoryDeadLetterWriter(Func<DeadLetterRecord, CancellationToken, Task> replayCallback = null)
        {
            _replayCallback = replayCallback;
        }

        public Task WriteAsync(DeadLetterRecord record, CancellationToken cancellationToken = default)
        {
            _store[record.DeadLetterId] = record;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<DeadLetterRecord>> QueryAsync(string topic, int maxRecords = 100, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<DeadLetterRecord> results = _store.Values
                .Where(r => string.IsNullOrEmpty(topic) || r.OriginalTopic == topic)
                .Take(maxRecords)
                .ToList();
            return Task.FromResult(results);
        }

        public async Task ReplayAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            if (!_store.TryGetValue(deadLetterId, out var record)) return;
            record.Status = "Replayed";
            if (_replayCallback != null)
                await _replayCallback(record, cancellationToken).ConfigureAwait(false);
        }

        public Task DiscardAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            if (_store.TryGetValue(deadLetterId, out var record))
                record.Status = "Discarded";
            return Task.CompletedTask;
        }

        public int Count => _store.Count;
    }
}
