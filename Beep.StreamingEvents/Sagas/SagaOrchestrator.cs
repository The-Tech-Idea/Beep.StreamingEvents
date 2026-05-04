using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Orchestrates a long-running saga by sequencing a list of <see cref="SagaStep{TState, TEvent}"/>
    /// instances, persisting state between steps, and triggering compensating transactions on failure
    /// or timeout.
    /// </summary>
    /// <typeparam name="TState">Saga state type — must have a public parameterless constructor.</typeparam>
    public sealed class SagaOrchestrator<TState> where TState : ISagaState, new()
    {
        private const int MaxConcurrencyRetries = 3;

        private readonly IReadOnlyList<SagaStep<TState, object>> _steps;
        private readonly ISagaStateStore<TState>                 _store;
        private readonly EventStreamingCoordinator               _coordinator;
        private readonly IEventSerializer                        _serializer;
        private readonly ILogger<SagaOrchestrator<TState>>       _logger;

        // correlationId → sagaId — enables O(1) lookup when receiving reply events
        // P6-03 G-6 (FIXED): _correlationIndex is now rebuilt on startup via RebuildCorrelationIndexAsync().
        // If a correlationId is not found in the index, HandleEventAsync falls back to scanning
        // the state store for sagas with matching CorrelationId.
        private readonly ConcurrentDictionary<string, string>    _correlationIndex = new(StringComparer.Ordinal);

        /// <param name="steps">Ordered list of saga steps (event type erased to object).</param>
        /// <param name="store">Persistence store for saga instances.</param>
        /// <param name="coordinator">Used to publish commands to downstream services.</param>
        /// <param name="serializer">Payload serializer (for outbound command envelopes).</param>
        /// <param name="logger">Optional logger; when null a no-op logger is used.</param>
        public SagaOrchestrator(
            IReadOnlyList<SagaStep<TState, object>> steps,
            ISagaStateStore<TState>                 store,
            EventStreamingCoordinator               coordinator,
            IEventSerializer                        serializer,
            ILogger<SagaOrchestrator<TState>>?      logger = null)
        {
            _steps       = steps       ?? throw new ArgumentNullException(nameof(steps));
            _store       = store       ?? throw new ArgumentNullException(nameof(store));
            _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
            _serializer  = serializer  ?? throw new ArgumentNullException(nameof(serializer));
            _logger      = logger      ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<SagaOrchestrator<TState>>.Instance;
        }

        // ── Recovery ────────────────────────────────────────────────────────────

        /// <summary>
        /// Rebuilds the in-memory correlation index by scanning the state store for
        /// sagas in <see cref="SagaStatus.Running"/> or <see cref="SagaStatus.WaitingForReply"/> state.
        /// Call this after a process restart to restore correlation routing (fixes P6-03 G-1/G-6).
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The number of correlation mappings restored.</returns>
        public async Task<int> RebuildCorrelationIndexAsync(CancellationToken cancellationToken = default)
        {
            int restored = 0;

            await foreach (var saga in _store.ListByStatusAsync(SagaStatus.Running, cancellationToken)
                                              .ConfigureAwait(false))
            {
                if (!string.IsNullOrEmpty(saga.CorrelationId))
                {
                    _correlationIndex[saga.CorrelationId] = saga.SagaId;
                    restored++;
                }
            }

            await foreach (var saga in _store.ListByStatusAsync(SagaStatus.WaitingForReply, cancellationToken)
                                              .ConfigureAwait(false))
            {
                if (!string.IsNullOrEmpty(saga.CorrelationId))
                {
                    _correlationIndex[saga.CorrelationId] = saga.SagaId;
                    restored++;
                }
            }

            _logger.LogInformation("Rebuilt saga correlation index: {Restored} mappings restored", restored);
            return restored;
        }

        // ── Start ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Creates a new saga instance, publishes the initial command to
        /// <paramref name="commandTopic"/>, and persists the instance in <see cref="SagaStatus.Running"/> state.
        /// </summary>
        /// <exception cref="SagaAlreadyExistsException">
        /// Thrown when a saga with the same <paramref name="sagaId"/> already exists.
        /// </exception>
        public async Task<SagaInstance<TState>> StartAsync<TCommand>(
            string            sagaId,
            string            correlationId,
            string            commandTopic,
            TCommand          initialCommand,
            CancellationToken cancellationToken = default)
        {
            // Guard: reject duplicate starts
            var existing = await _store.LoadAsync(sagaId, cancellationToken).ConfigureAwait(false);
            if (existing != null)
                throw new SagaAlreadyExistsException(sagaId);

            var instance = new SagaInstance<TState>
            {
                SagaId             = sagaId,
                SagaName           = typeof(TState).Name,
                Status             = SagaStatus.Running,
                State              = new TState(),
                CurrentStepIndex   = 0,
                CompletedStepNames = Array.Empty<string>(),
                StartedAt          = DateTimeOffset.UtcNow,
                LastUpdatedAt      = DateTimeOffset.UtcNow,
                CorrelationId      = correlationId,
                Version            = 0
            };

            // Persist before publishing — ensures idempotency on replay
            // P6-03 G-1: use 0 (standard "new item" sentinel) instead of -1
            await _store.SaveAsync(instance, expectedVersion: 0, cancellationToken).ConfigureAwait(false);
            _correlationIndex[correlationId] = sagaId;

            // Publish the initial command
            var envelope = new EventEnvelope<TCommand>
            {
                EventType     = typeof(TCommand).FullName ?? typeof(TCommand).Name,
                Topic         = commandTopic,
                CorrelationId = correlationId,
                CausationId   = sagaId,
                Payload       = initialCommand
            };

            await _coordinator.PublishAsync(envelope, cancellationToken).ConfigureAwait(false);

            // Transition to WaitingForReply if steps are defined
            if (_steps.Count > 0)
            {
                var expectedVersion = instance.Version;
                instance.Status       = SagaStatus.WaitingForReply;
                instance.LastUpdatedAt = DateTimeOffset.UtcNow;
                instance.Version++;
                await _store.SaveAsync(instance, expectedVersion, cancellationToken).ConfigureAwait(false);
            }

            return instance;
        }

        // ── Handle incoming reply event ───────────────────────────────────────

        /// <summary>
        /// Routes an incoming reply event to the saga identified by <paramref name="correlationId"/>.
        /// <list type="bullet">
        ///   <item>Matches the event to the current expected step by type name.</item>
        ///   <item>Calls the step's <c>Handle</c> delegate to advance state.</item>
        ///   <item>Advances <see cref="SagaInstance{TState}.CurrentStepIndex"/>.</item>
        ///   <item>Transitions to <see cref="SagaStatus.Completed"/> when all steps are done.</item>
        ///   <item>Retries up to <see cref="MaxConcurrencyRetries"/> times on <see cref="SagaConcurrencyException"/>.</item>
        ///   <item>Skips silently when the step was already completed (idempotency).</item>
        /// </list>
        /// </summary>
        public async Task HandleEventAsync<TEvent>(
            string              correlationId,
            ReceivedEvent<TEvent> receivedEvent,
            CancellationToken   cancellationToken = default)
        {
            string sagaId;

            // Fast path: in-memory correlation index
            if (_correlationIndex.TryGetValue(correlationId, out sagaId))
                goto RouteEvent;

            // Fallback (P6-03 G-6 fix): scan state store for saga with matching CorrelationId.
            // This handles replies after a process restart before RebuildCorrelationAsync is called.
            sagaId = await FindSagaByCorrelationIdAsync(correlationId, cancellationToken).ConfigureAwait(false);
            if (sagaId is null)
                return; // unknown correlation — not our saga

            // Cache the found mapping for future lookups
            _correlationIndex[correlationId] = sagaId;

        RouteEvent:
            for (var retry = 0; retry <= MaxConcurrencyRetries; retry++)
            {
                var instance = await _store.LoadAsync(sagaId, cancellationToken).ConfigureAwait(false);
                if (instance == null) return;

                // Only process Running / WaitingForReply states
                if (instance.Status != SagaStatus.Running &&
                    instance.Status != SagaStatus.WaitingForReply)
                    return;

                var stepIndex = instance.CurrentStepIndex;
                if (stepIndex >= _steps.Count) return;

                var step = _steps[stepIndex];

                // Validate that this event matches the expected reply type for the current step
                var replyType = typeof(TEvent).FullName ?? typeof(TEvent).Name;
                if (!string.Equals(step.ExpectedReplyType, replyType, StringComparison.Ordinal))
                    return;

                // Idempotency guard — skip if step already in completed list
                if (instance.CompletedStepNames.Contains(step.StepName, StringComparer.Ordinal))
                    return;

                // Execute the step's forward-handler
                TState newState;
                try
                {
                    newState = await step.Handle(instance.State, (object)receivedEvent.Envelope.Payload!, cancellationToken)
                                         .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    await MarkFailedAsync(instance, $"Step '{step.StepName}' handler threw: {ex.Message}", cancellationToken)
                          .ConfigureAwait(false);
                    // Trigger compensation for any steps already completed
                    if (instance.CompletedStepNames.Count > 0)
                        await TriggerCompensationAsync(instance.SagaId, $"Step '{step.StepName}' handler threw: {ex.Message}", cancellationToken)
                              .ConfigureAwait(false);
                    return;
                }

                // Update instance
                var completed = new List<string>(instance.CompletedStepNames) { step.StepName };
                instance.State              = newState;
                instance.CompletedStepNames = completed;
                instance.CurrentStepIndex   = stepIndex + 1;
                instance.LastUpdatedAt      = DateTimeOffset.UtcNow;
                instance.Status             = instance.CurrentStepIndex >= _steps.Count
                                              ? SagaStatus.Completed
                                              : SagaStatus.WaitingForReply;

                if (instance.Status == SagaStatus.Completed)
                    instance.CompletedAt = DateTimeOffset.UtcNow;

                var expectedVersion = instance.Version;
                instance.Version++;

                try
                {
                    await _store.SaveAsync(instance, expectedVersion, cancellationToken).ConfigureAwait(false);
                    return; // success — exit retry loop
                }
                catch (SagaConcurrencyException) when (retry < MaxConcurrencyRetries)
                {
                    // Back off briefly then reload and retry
                    await Task.Delay(TimeSpan.FromMilliseconds(50 * (retry + 1)), cancellationToken)
                              .ConfigureAwait(false);
                }
            }
        }

        // ── Compensation ──────────────────────────────────────────────────────

        /// <summary>
        /// Triggers compensation for the given saga, walking completed steps in reverse order
        /// and calling each step's <see cref="SagaStep{TState, TEvent}.Compensate"/> delegate.
        /// </summary>
        public async Task TriggerCompensationAsync(
            string            sagaId,
            string            reason,
            CancellationToken cancellationToken = default)
        {
            var instance = await _store.LoadAsync(sagaId, cancellationToken).ConfigureAwait(false);
            if (instance == null) return;

            instance.Status        = SagaStatus.Compensating;
            instance.FailureReason = reason;
            instance.LastUpdatedAt = DateTimeOffset.UtcNow;
            var markCompensatingVersion = instance.Version;
            instance.Version++;
            await _store.SaveAsync(instance, markCompensatingVersion, cancellationToken).ConfigureAwait(false);

            // Walk completed step names in reverse; find step by name and compensate
            var completedInOrder = instance.CompletedStepNames.ToList();
            completedInOrder.Reverse();

            bool anyCompensationFailed = false;

            foreach (var stepName in completedInOrder)
            {
                var step = _steps.FirstOrDefault(s =>
                    string.Equals(s.StepName, stepName, StringComparison.Ordinal));
                if (step?.Compensate == null) continue;

                try
                {
                    await step.Compensate(instance.State, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Compensation failed for step '{Step}' in saga {SagaId}",
                        stepName, sagaId);
                    anyCompensationFailed = true;
                }
            }

            instance.Status       = anyCompensationFailed ? SagaStatus.Failed : SagaStatus.Compensated;
            instance.CompletedAt  = DateTimeOffset.UtcNow;
            instance.LastUpdatedAt = DateTimeOffset.UtcNow;
            var finalizeVersion = instance.Version;
            instance.Version++;
            await _store.SaveAsync(instance, finalizeVersion, cancellationToken).ConfigureAwait(false);
        }

        // ── Status query ──────────────────────────────────────────────────────

        /// <summary>Returns the current snapshot of a saga instance, or <c>null</c> if not found.</summary>
        public Task<SagaInstance<TState>?> GetStatusAsync(
            string            sagaId,
            CancellationToken cancellationToken = default)
            => _store.LoadAsync(sagaId, cancellationToken);

        // ── Timeout sweep ─────────────────────────────────────────────────────

        /// <summary>
        /// Scans for timed-out saga instances and triggers compensation for each one.
        /// Should be called periodically by a background scheduler, or use
        /// <see cref="StartTimeoutMonitorAsync"/> for a built-in background loop.
        /// <para><b>P6-03 G-7:</b> Timeout is global: sagas are considered timed-out when
        /// <c>LastUpdatedAt &lt; before</c>.  There is no per-step deadline.</para>
        /// </summary>
        public async Task TimeoutCheckAsync(CancellationToken cancellationToken = default)
        {
            var before = DateTimeOffset.UtcNow;

            await foreach (var timedOut in _store.ListTimedOutAsync(before, cancellationToken)
                                                  .ConfigureAwait(false))
            {
                var stepIndex = timedOut.CurrentStepIndex;
                var stepName  = stepIndex < _steps.Count ? _steps[stepIndex].StepName : "<unknown>";

                // Mark as timed out before compensating
                timedOut.Status        = SagaStatus.TimedOut;
                timedOut.FailureReason = $"Timed out at step '{stepName}'.";
                timedOut.LastUpdatedAt = DateTimeOffset.UtcNow;

                try
                {
                    var expectedVersion = timedOut.Version;
                    timedOut.Version++;
                    await _store.SaveAsync(timedOut, expectedVersion, cancellationToken).ConfigureAwait(false);
                    await TriggerCompensationAsync(timedOut.SagaId, timedOut.FailureReason!, cancellationToken)
                          .ConfigureAwait(false);
                }
                catch
                {
                    // Best-effort — continue scanning other timed-out sagas
                }
            }
        }

        // ── Background timeout monitor ────────────────────────────────────────

        private TimeSpan _timeoutCheckInterval = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Gets or sets how often the background timeout monitor polls for expired sagas.
        /// Default is 10 seconds.
        /// </summary>
        public TimeSpan TimeoutCheckInterval
        {
            get => _timeoutCheckInterval;
            set => _timeoutCheckInterval = value > TimeSpan.Zero ? value : TimeSpan.FromSeconds(10);
        }

        /// <summary>
        /// Starts a background loop that periodically scans for timed-out sagas and
        /// triggers compensation for each one.  Run this as a long-lived background task
        /// (e.g. via <c>_ = orchestrator.StartTimeoutMonitorAsync(stoppingToken)</c>).
        /// </summary>
        public async Task StartTimeoutMonitorAsync(CancellationToken cancellationToken = default)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_timeoutCheckInterval, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                try
                {
                    await TimeoutCheckAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error during saga timeout sweep; will retry after {Interval}",
                        _timeoutCheckInterval);
                }
            }
        }

        // ── Private helpers ───────────────────────────────────────────────────

        private async Task<string?> FindSagaByCorrelationIdAsync(
            string correlationId,
            CancellationToken ct)
        {
            // Scan Running sagas first
            await foreach (var saga in _store.ListByStatusAsync(SagaStatus.Running, ct).ConfigureAwait(false))
            {
                if (string.Equals(saga.CorrelationId, correlationId, StringComparison.Ordinal))
                    return saga.SagaId;
            }

            // Then WaitingForReply sagas
            await foreach (var saga in _store.ListByStatusAsync(SagaStatus.WaitingForReply, ct).ConfigureAwait(false))
            {
                if (string.Equals(saga.CorrelationId, correlationId, StringComparison.Ordinal))
                    return saga.SagaId;
            }

            return null;
        }

        private async Task MarkFailedAsync(
            SagaInstance<TState> instance,
            string               reason,
            CancellationToken    ct)
        {
            instance.Status        = SagaStatus.Failed;
            instance.FailureReason = reason;
            instance.CompletedAt   = DateTimeOffset.UtcNow;
            instance.LastUpdatedAt = DateTimeOffset.UtcNow;
            var expectedVersion = instance.Version;
            instance.Version++;

            await _store.SaveAsync(instance, expectedVersion, ct).ConfigureAwait(false);
        }
    }
}
