using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Single-process (in-memory) implementation of <see cref="IDistributedLock"/>.
    /// Suitable for testing and single-instance deployments.
    /// Thread-safe: each named lock is guarded by a per-name <see cref="SemaphoreSlim"/>.
    /// </summary>
    public sealed class InMemoryDistributedLock : IDistributedLock
    {
        private sealed class LockState
        {
            public string LockToken { get; set; }
            public string OwnerId   { get; set; }
            public DateTimeOffset ExpiresAt { get; set; }
        }

        // Per-name mutual-exclusion semaphores (lazily created, never removed)
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _semaphores = new(StringComparer.Ordinal);
        // Held-lock records; absent = lock is free
        private readonly ConcurrentDictionary<string, LockState> _locks = new(StringComparer.Ordinal);

        private SemaphoreSlim GetSemaphore(string lockName) =>
            _semaphores.GetOrAdd(lockName, _ => new SemaphoreSlim(1, 1));

        // ── IDistributedLock ──────────────────────────────────────────────────

        public async Task<LockAcquireResult> TryAcquireAsync(
            string lockName,
            TimeSpan ttl,
            string ownerId,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(lockName);
            ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);

            var sem = GetSemaphore(lockName);
            await sem.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Check if an unexpired entry already exists
                if (_locks.TryGetValue(lockName, out var existing)
                    && DateTimeOffset.UtcNow < existing.ExpiresAt)
                {
                    return LockAcquireResult.NotAcquired(existing.OwnerId);
                }

                // Grant (or overwrite an expired entry)
                var token    = Guid.NewGuid().ToString("N");
                var expiresAt = DateTimeOffset.UtcNow.Add(ttl);

                _locks[lockName] = new LockState
                {
                    LockToken = token,
                    OwnerId   = ownerId,
                    ExpiresAt = expiresAt
                };

                return LockAcquireResult.Success(token, ownerId, expiresAt);
            }
            finally
            {
                sem.Release();
            }
        }

        public async Task ReleaseAsync(
            string lockName,
            string lockToken,
            CancellationToken cancellationToken = default)
        {
            var sem = GetSemaphore(lockName);
            await sem.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_locks.TryGetValue(lockName, out var state) && state.LockToken == lockToken)
                    _locks.TryRemove(lockName, out _);
                // Mismatch or absent = no-op (broken/stale release is safe to ignore)
            }
            finally
            {
                sem.Release();
            }
        }

        public async Task<bool> RenewAsync(
            string lockName,
            string lockToken,
            TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            var sem = GetSemaphore(lockName);
            await sem.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_locks.TryGetValue(lockName, out var state) && state.LockToken == lockToken)
                {
                    state.ExpiresAt = DateTimeOffset.UtcNow.Add(ttl);
                    return true;
                }
                return false;
            }
            finally
            {
                sem.Release();
            }
        }

        public Task<bool> IsHeldByAsync(
            string lockName,
            string ownerId,
            CancellationToken cancellationToken = default)
        {
            var held = _locks.TryGetValue(lockName, out var state)
                       && state.OwnerId == ownerId
                       && DateTimeOffset.UtcNow < state.ExpiresAt;
            return Task.FromResult(held);
        }

        public Task<string> GetOwnerAsync(
            string lockName,
            CancellationToken cancellationToken = default)
        {
            if (_locks.TryGetValue(lockName, out var state) && DateTimeOffset.UtcNow < state.ExpiresAt)
                return Task.FromResult(state.OwnerId);
            return Task.FromResult<string>(null);
        }
    }
}
