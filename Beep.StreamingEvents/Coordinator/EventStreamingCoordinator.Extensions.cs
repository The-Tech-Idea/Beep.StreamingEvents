using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Extension methods on <see cref="EventStreamingCoordinator"/> for subsystem integration:
    /// reactive streams, replay, saga orchestration, managed consumers, outbox, telemetry, and validation.
    /// </summary>
    public partial class EventStreamingCoordinator
    {
        // ── Reactive integration ──────────────────────────────────────────────

        /// <summary>
        /// Returns a reactive event stream for the given topic and consumer group.
        /// Uses <see cref="ReactiveStreamBridge"/> to convert the internal
        /// <see cref="IAsyncEnumerable{T}"/> subscribe path into an <see cref="IReactiveEventStream{T}"/>.
        /// </summary>
        public IReactiveEventStream<ReceivedEvent<T>> AsReactive<T>(
            string topic,
            string consumerGroup,
            CancellationToken cancellationToken = default)
        {
            ThrowIfNotRunning();

            var brokerRequest = StreamConsumePrimitives.CreateSubscribeRequest(
                topic,
                consumerGroup,
                autoCommit: false,
                maxConcurrency: 1);

            var asyncStream = SubscribeToAsyncEnumerable<T>(brokerRequest, cancellationToken);
            return ReactiveStreamBridge.CreateReactiveStream(asyncStream, cancellationToken);
        }

        /// <summary>
        /// Internal helper that produces an <see cref="IAsyncEnumerable{T}"/> of <see cref="ReceivedEvent{T}"/>
        /// from a broker subscribe request by reusing the coordinator's consumer runtime projection.
        /// </summary>
        private System.Collections.Generic.IAsyncEnumerable<ReceivedEvent<T>> SubscribeToAsyncEnumerable<T>(
            BrokerSubscribeRequest request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            return ConsumerRuntime.SubscribeAsync<T>(request, cancellationToken);
        }

        // ── Replay integration ────────────────────────────────────────────────

        /// <summary>
        /// Replays events from a topic using the registered <see cref="StreamReplayCoordinator"/>.
        /// Call <see cref="EnableReplay"/> first, or pass a replayer instance directly.
        /// </summary>
        public Task<ReplayResult> ReplayAsync<T>(
            ReplayRequest request,
            Func<ReceivedEvent<T>, CancellationToken, Task> handler,
            CancellationToken cancellationToken = default) =>
            ExtensionsRuntime.ReplayAsync(request, handler, cancellationToken);

        /// <summary>
        /// Enables the replay subsystem by configuring a <see cref="StreamReplayCoordinator"/>
        /// that uses this coordinator's broker and serializer.
        /// </summary>
        public void EnableReplay(IBrokerAdminClient adminClient = null) =>
            ExtensionsRuntime.EnableReplay(adminClient);

        // ── Managed consumer builder ──────────────────────────────────────────

        /// <summary>
        /// Creates a fluent builder for a managed consumer that wraps the coordinator's
        /// subscribe + worker pool + backpressure + retry routing.
        /// </summary>
        public ManagedConsumerBuilder<T> CreateManagedConsumer<T>(string topic, string consumerGroup = null) =>
            ExtensionsRuntime.CreateManagedConsumer<T>(topic, consumerGroup);

        // ── Saga integration ──────────────────────────────────────────────────

        /// <summary>
        /// Creates a <see cref="SagaOrchestrator{TState}"/> wired to this coordinator for
        /// publishing commands and subscribing to reply events.
        /// </summary>
        public SagaOrchestrator<TState> CreateSaga<TState>(
            System.Collections.Generic.IReadOnlyList<SagaStep<TState, object>> steps,
            ISagaStateStore<TState> stateStore) where TState : ISagaState, new()
        {
            return new SagaOrchestrator<TState>(steps, stateStore, this, _serializer);
        }

        // ── Outbox integration ────────────────────────────────────────────────

        /// <summary>
        /// Enables the outbox pattern by starting an <see cref="OutboxDispatcherService"/>
        /// that polls the given <paramref name="store"/> and publishes pending records to the broker.
        /// </summary>
        /// <param name="store">The outbox persistence store.</param>
        /// <param name="pollInterval">
        /// How often the dispatcher checks for new outbox records. Default: 5 seconds.
        /// </param>
        /// <param name="batchSize">Maximum number of records fetched per poll cycle. Default: 50.</param>
        public void EnableOutbox(IOutboxStore store, TimeSpan? pollInterval = null, int batchSize = 50) =>
            ExtensionsRuntime.EnableOutbox(store, pollInterval, batchSize);

        // ── Telemetry integration ─────────────────────────────────────────────

        /// <summary>
        /// Registers an <see cref="IConsumerLagMonitor"/> with the built-in
        /// <see cref="StreamTelemetryInstrumentation"/> so the <c>beep.streaming.consumer.lag</c>
        /// observable gauge is backed by live data.
        /// </summary>
        public static void EnableTelemetry(IConsumerLagMonitor? lagMonitor = null)
        {
            if (lagMonitor != null)
                StreamTelemetryInstrumentation.RegisterLagGauge(lagMonitor);
        }

        // ── Validation integration ────────────────────────────────────────────

        /// <summary>
        /// Lints a set of topic descriptors using the given <see cref="StreamSchemaLinter"/>.
        /// Intended to run at startup or in a CI gate.
        /// </summary>
        public IReadOnlyList<StreamLintResult> ValidateTopics(
            StreamSchemaLinter linter,
            IEnumerable<TopicDescriptor> descriptors)
        {
            ArgumentNullException.ThrowIfNull(linter);
            ArgumentNullException.ThrowIfNull(descriptors);
            return linter.LintAll(descriptors);
        }
    }
}
