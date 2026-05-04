using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.Report;

namespace TheTechIdea.Beep.StreamandEvents
{
    public partial class EventStreamingCoordinator
    {
        // ── Lifecycle ───────────────────────────────────────────────────────────

        /// <summary>
        /// Connects the broker adapter and marks the coordinator as running.
        /// Call once at application startup.
        /// </summary>
        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_running) return;

            // Build interceptor chains if the caller has not already done so explicitly.
            if (_producerChain is null || _consumerChain is null)
                BuildPipeline();

            await _broker.ConnectAsync(cancellationToken).ConfigureAwait(false);
            _running = true;

            // Start leader election (no-op when not configured).
            await StartLeadershipAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Gracefully stops the coordinator: drains in-flight consumers,
        /// then disconnects from the broker.
        /// </summary>
        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (!_running) return;
            _running = false;

            // Resign leadership before disconnecting (lets a follower take over immediately).
            await StopLeadershipAsync(cancellationToken).ConfigureAwait(false);

            // Signal all registered consumer loops to stop via the cancellation token
            // (consumers hold their own CancellationTokenSource linked to the host lifetime).

            await _broker.DisconnectAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Ensures a topic exists on the broker, creating it if needed.</summary>
        public async Task EnsureTopicAsync(string topicName, CancellationToken cancellationToken = default)
        {
            if (!TryGetTopic(topicName, out var descriptor))
                throw new InvalidOperationException($"Topic '{topicName}' is not registered. Call RegisterTopic first.");

            await _broker.EnsureTopicAsync(descriptor, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Ensures a topic exists with quota enforcement for the specified tenant.
        /// Checks topic creation quota before creating the topic.
        /// </summary>
        /// <param name="topicName">The topic name to ensure.</param>
        /// <param name="tenantId">The tenant ID to check quota against.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task EnsureTopicAsync(string topicName, string tenantId, CancellationToken cancellationToken = default)
        {
            if (!TryGetTopic(topicName, out var descriptor))
                throw new InvalidOperationException($"Topic '{topicName}' is not registered. Call RegisterTopic first.");

            // Quota enforcement gate for topic creation (R3-P5-04 G-5 fix)
            if (_quotaEnforcement != null && !string.IsNullOrEmpty(tenantId))
            {
                var quotaResult = _quotaEnforcement.CheckTopicCreation(tenantId);
                if (!quotaResult.Allowed)
                    throw new InvalidOperationException($"Quota exceeded: {quotaResult.Message}");
            }

            await _broker.EnsureTopicAsync(descriptor, cancellationToken).ConfigureAwait(false);
        }

        // ── Lifecycle guard ─────────────────────────────────────────────────────

        /// <summary>
        /// Guards all publish, consume, and stream operations.
        /// Throws if the coordinator has been disposed or has not been started.
        /// Declared here (Lifecycle partial) because it is a lifecycle state check
        /// used across Producer, Consumer, and Extensions partials.
        /// </summary>
        private void ThrowIfNotRunning()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_running) throw new InvalidOperationException("EventStreamingCoordinator is not started. Call StartAsync first.");
        }

        // ── IDisposable / IAsyncDisposable ─────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try { _extensionsRuntime?.Dispose(); }
            catch { /* best-effort on dispose */ }

            // Fire-and-forget disconnect — blocking here can cause thread-pool starvation
            // when many coordinators are disposed concurrently (e.g. during shutdown).
            _ = DisconnectAsyncCore(CancellationToken.None);

            GC.SuppressFinalize(this);
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;

            try { _extensionsRuntime?.Dispose(); }
            catch { /* best-effort on dispose */ }

            if (_running)
            {
                try { await _broker.DisconnectAsync(CancellationToken.None).ConfigureAwait(false); }
                catch { /* best-effort on dispose */ }
                _running = false;
            }

            GC.SuppressFinalize(this);
        }

        private async Task DisconnectAsyncCore(CancellationToken ct)
        {
            if (!_running) return;
            try { await _broker.DisconnectAsync(ct).ConfigureAwait(false); }
            catch { /* best-effort */ }
            finally { _running = false; }
        }
    }
}
