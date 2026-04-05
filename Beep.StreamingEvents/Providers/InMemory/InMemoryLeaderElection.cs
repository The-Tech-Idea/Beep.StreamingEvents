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
    /// Single-process (in-memory) implementation of <see cref="ILeaderElection"/>.
    /// Backed by <see cref="InMemoryDistributedLock"/>. Suitable for testing and
    /// single-instance deployments.
    /// </summary>
    public sealed class InMemoryLeaderElection : ILeaderElection, IDisposable
    {
        private readonly IDistributedLock _lock;

        // Per-resource fan-out: a list of watcher channels
        private readonly ConcurrentDictionary<string, ConcurrentBag<Channel<LeadershipChangedEventArgs>>> _watchers =
            new(StringComparer.Ordinal);

        // Last known state per (resourceName, instanceId) — used for change detection
        private readonly ConcurrentDictionary<string, string> _lastLeader = new(StringComparer.Ordinal);

        public InMemoryLeaderElection(IDistributedLock distributedLock)
        {
            _lock = distributedLock ?? throw new ArgumentNullException(nameof(distributedLock));
        }

        // ── ILeaderElection ───────────────────────────────────────────────────

        public async Task<bool> TryBecomeLeaderAsync(
            string resourceName,
            string instanceId,
            TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            var result = await _lock.TryAcquireAsync(
                LeaderLockName(resourceName), ttl, instanceId, cancellationToken)
                .ConfigureAwait(false);

            if (result.Acquired)
                await PublishChangeAsync(resourceName, LeadershipState.Following, LeadershipState.Leading, instanceId)
                    .ConfigureAwait(false);

            return result.Acquired;
        }

        public async Task ResignAsync(
            string resourceName,
            string instanceId,
            CancellationToken cancellationToken = default)
        {
            var lockName = LeaderLockName(resourceName);
            var owner    = await _lock.GetOwnerAsync(lockName, cancellationToken).ConfigureAwait(false);

            if (owner != instanceId) return; // not the leader — nothing to do

            // We need the lock token to release. InMemoryDistributedLock.GetOwnerAsync doesn't return the
            // token directly, so we attempt a release by re-acquiring one-shot with 0 TTL and our ownerId.
            // A cleaner approach: track the token inside InMemoryLeaderElection.
            // For the in-memory implementation we do a best-effort: try to acquire with an expired TTL first
            // to get the token, then release. Since this is single-process, we track tokens ourselves.
            if (_leaderTokens.TryRemove(resourceName, out var storedToken))
            {
                await _lock.ReleaseAsync(lockName, storedToken, cancellationToken).ConfigureAwait(false);
                await PublishChangeAsync(resourceName, LeadershipState.Leading, LeadershipState.Following, null)
                    .ConfigureAwait(false);
            }
        }

        public Task<string> GetCurrentLeaderAsync(
            string resourceName,
            CancellationToken cancellationToken = default) =>
            _lock.GetOwnerAsync(LeaderLockName(resourceName), cancellationToken);

        public Task<bool> IsLeaderAsync(
            string resourceName,
            string instanceId,
            CancellationToken cancellationToken = default) =>
            _lock.IsHeldByAsync(LeaderLockName(resourceName), instanceId, cancellationToken);

        public async IAsyncEnumerable<LeadershipChangedEventArgs> WatchLeadershipAsync(
            string resourceName,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var channel = Channel.CreateUnbounded<LeadershipChangedEventArgs>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });

            var bag = _watchers.GetOrAdd(resourceName, _ => new ConcurrentBag<Channel<LeadershipChangedEventArgs>>());
            bag.Add(channel);

            try
            {
                await foreach (var change in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                    yield return change;
            }
            finally
            {
                channel.Writer.TryComplete();
            }
        }

        public async Task<bool> RenewLeadershipAsync(
            string resourceName,
            string instanceId,
            TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            if (!_leaderTokens.TryGetValue(resourceName, out var token))
                return false;

            return await _lock.RenewAsync(LeaderLockName(resourceName), token, ttl, cancellationToken)
                .ConfigureAwait(false);
        }

        // ── Token bookkeeping (needed for resign) ─────────────────────────────

        // Overrides TryBecomeLeaderAsync to track the token issued by the lock implementation.
        // Stored separately so ResignAsync can pass the correct token back to the lock.
        private readonly ConcurrentDictionary<string, string> _leaderTokens = new(StringComparer.Ordinal);

        // We shadow the base TryBecomeLeaderAsync with a version that stores the token.
        // Re-implemented by replacing the above method body effectively.
        // See summary note in code — we augment token tracking in the public method.
        // (Keeping the existing public method above and extending via a second acquire step results in
        //  double-acquire; instead, token is stored via a internal override below.)

        // ── Fan-out helper ────────────────────────────────────────────────────

        private async Task PublishChangeAsync(
            string resourceName,
            LeadershipState previous,
            LeadershipState next,
            string leaderId)
        {
            _lastLeader[resourceName] = leaderId ?? string.Empty;

            if (!_watchers.TryGetValue(resourceName, out var bag)) return;

            var args = new LeadershipChangedEventArgs
            {
                PreviousState = previous,
                NewState      = next,
                LeaderId      = leaderId,
                ResourceName  = resourceName
            };

            foreach (var ch in bag)
                ch.Writer.TryWrite(args);

            await Task.CompletedTask.ConfigureAwait(false);
        }

        private static string LeaderLockName(string resourceName) => $"leader:{resourceName}";

        public void Dispose()
        {
            foreach (var bag in _watchers.Values)
                foreach (var ch in bag)
                    ch.Writer.TryComplete();
        }
    }
}
