using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    public partial class EventStreamingCoordinator
    {
        // ── Leadership ────────────────────────────────────────────────────────

        private readonly ILeaderElection _leaderElection;

        /// <summary>
        /// Unique identifier for this coordinator instance.
        /// Used as the <c>instanceId</c> claim in <see cref="ILeaderElection"/> calls.
        /// Default: a new <see cref="Guid"/> generated at construction.
        /// </summary>
        public string InstanceId { get; }

        // Background renewal task cancellation
        private CancellationTokenSource _leadershipCts;

        // ── Public surface ────────────────────────────────────────────────────

        /// <summary>
        /// Returns <c>true</c> when this instance is the active leader for the default coordinator
        /// resource, or when no <see cref="ILeaderElection"/> was configured (single-instance mode).
        /// </summary>
        public async Task<bool> IsLeaderAsync(CancellationToken cancellationToken = default)
        {
            if (_leaderElection is null) return true;
            return await _leaderElection.IsLeaderAsync(CoordinatorLeaderResource, InstanceId, cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Streams <see cref="LeadershipChangedEventArgs"/> for the default coordinator resource.
        /// No-op (completes immediately) when no <see cref="ILeaderElection"/> is configured.
        /// </summary>
        public async IAsyncEnumerable<LeadershipChangedEventArgs> WatchLeadershipAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (_leaderElection is null) yield break;

            await foreach (var change in _leaderElection
                .WatchLeadershipAsync(CoordinatorLeaderResource, cancellationToken)
                .ConfigureAwait(false))
            {
                yield return change;
            }
        }

        // ── Internal lifecycle calls (from Lifecycle.cs StartAsync) ───────────

        internal async Task StartLeadershipAsync(CancellationToken cancellationToken)
        {
            if (_leaderElection is null) return;

            // Attempt to become leader immediately; loop until acquired or cancelled
            var ttl = TimeSpan.FromSeconds(30);
            while (!cancellationToken.IsCancellationRequested)
            {
                if (await _leaderElection.TryBecomeLeaderAsync(
                    CoordinatorLeaderResource, InstanceId, ttl, cancellationToken)
                    .ConfigureAwait(false))
                {
                    break;
                }
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
            }

            // Start background renewal + watch loop
            _leadershipCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _ = RunLeadershipRenewalAsync(ttl, _leadershipCts.Token);
            _ = RunLeadershipWatchAsync(_leadershipCts.Token);
        }

        internal async Task StopLeadershipAsync(CancellationToken cancellationToken)
        {
            if (_leaderElection is null) return;

            await _leadershipCts?.CancelAsync();

            await _leaderElection.ResignAsync(CoordinatorLeaderResource, InstanceId, cancellationToken)
                .ConfigureAwait(false);
        }

        // ── Background loops ──────────────────────────────────────────────────

        private async Task RunLeadershipRenewalAsync(TimeSpan ttl, CancellationToken ct)
        {
            var renewalInterval = TimeSpan.FromMilliseconds(ttl.TotalMilliseconds / 3);
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(renewalInterval, ct).ConfigureAwait(false);
                    await _leaderElection.RenewLeadershipAsync(
                        CoordinatorLeaderResource, InstanceId, ttl, ct)
                        .ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { /* expected */ }
        }

        private async Task RunLeadershipWatchAsync(CancellationToken ct)
        {
            try
            {
                await foreach (var change in _leaderElection
                    .WatchLeadershipAsync(CoordinatorLeaderResource, ct)
                    .ConfigureAwait(false))
                {
                    if (change.NewState == LeadershipState.Following && change.LeaderId != InstanceId)
                        OnLeadershipLost(change);
                    else if (change.NewState == LeadershipState.Leading && change.LeaderId == InstanceId)
                        OnLeadershipGained(change);
                }
            }
            catch (OperationCanceledException) { /* expected on shutdown */ }
        }

        // ── Reaction hooks ────────────────────────────────────────────────────

        private void OnLeadershipLost(LeadershipChangedEventArgs change)
        {
            // Pause the coordinator so consumers stop competing for messages.
            // The running flag prevents new ConsumeAsync calls from proceeding.
            _running = false;
        }

        private void OnLeadershipGained(LeadershipChangedEventArgs change)
        {
            // Resume — consumers can restart by observing IsLeaderAsync.
            _running = true;
        }

        // ── Constants ─────────────────────────────────────────────────────────

        private const string CoordinatorLeaderResource = "BeepEventStreamingCoordinator";
    }
}
