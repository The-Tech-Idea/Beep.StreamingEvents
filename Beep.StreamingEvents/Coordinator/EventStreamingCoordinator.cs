using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Engine;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Central streaming orchestrator.
    /// Split into partial files by concern:
    ///   .Lifecycle.cs   — start/stop/dispose
    ///   .Producer.cs    — publish paths
    ///   .Consumer.cs    — consume loops
    ///   .Health.cs      — health checks and SLO evaluation
    ///   .Observability.cs — metrics, traces, alerting
    /// </summary>
    public partial class EventStreamingCoordinator : IStreamEndpoint, IBrokerAdminClient, ISubscriptionAdminService, IStreamRuntimeReadModel, IStreamNodeCoordinator, IStreamTopicBootstrapRuntime, IDisposable, IAsyncDisposable
    {
        private readonly IBrokerAdapter _broker;
        private readonly BeepStreamRuntimeServices _runtimeServices;
        private readonly IEventSerializer _serializer;
        private readonly IEventSchemaRegistry _schemaRegistry;
        private readonly IIdempotencyStore _idempotencyStore;
        private readonly IDeadLetterWriter _deadLetterWriter;
        private readonly IOutboxStore _outboxStore;
        private readonly IPayloadStore _payloadStore;

        // ── Subscription manager facade ───────────────────────────────────────
        private ISubscriptionAdminService? _subscriptionManager;
        private StreamRuntimeSubscriptionCoordinator? _runtimeSubscriptionCoordinator;

        /// <summary>Sets the subscription managers for non-ConsumerGroup subscription types.</summary>
        public void SetSubscriptionManagers(
            ExclusiveSubscriptionManager exclusiveManager,
            SharedSubscriptionDispatcher sharedDispatcher,
            FailoverSubscriptionManager failoverManager,
            KeySharedRouter keySharedRouter)
        {
            _runtimeSubscriptionCoordinator = new StreamRuntimeSubscriptionCoordinator(
                InstanceId,
                exclusiveManager,
                sharedDispatcher,
                failoverManager,
                keySharedRouter);
            _subscriptionManager = SubscriptionManagementServices.Create(
                exclusiveManager,
                sharedDispatcher,
                failoverManager,
                keySharedRouter,
                _runtimeSubscriptionCoordinator);
            _consumerRuntime = null;
        }

        /// <summary>Registered topic descriptors keyed by resolved topic name.</summary>
        private readonly ConcurrentDictionary<string, TopicDescriptor> _topics = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Registered SLO profiles keyed by "{topic}::{group}".</summary>
        private readonly ConcurrentDictionary<string, StreamSloProfile> _sloProfiles = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Counter for duplicate events skipped by idempotency checks.</summary>
        private long _duplicateEventsSkipped;

        /// <summary>Gets the number of duplicate events skipped since this coordinator was created.</summary>
        public long DuplicateEventsSkipped => Interlocked.Read(ref _duplicateEventsSkipped);

        /// <summary>Exposes the runtime broker used by the coordinator.</summary>
        public IBrokerAdapter Broker => _broker;

        /// <summary>Exposes the serializer used by the coordinator.</summary>
        public IEventSerializer Serializer => _serializer;

        /// <summary>
        /// Exposes the composed runtime services that were attached to this coordinator.
        /// This is the canonical runtime contract for provider-backed concerns beyond the hot broker path.
        /// </summary>
        public BeepStreamRuntimeServices RuntimeServices => _runtimeServices;

        /// <summary>
        /// Exposes the broker-admin surface without requiring callers to depend on
        /// the concrete coordinator as the broker-admin implementation.
        /// </summary>
        public IBrokerAdminClient BrokerAdminClient => AdminOperations;

        /// <summary>
        /// Exposes the payload store used by claim-check and object-store features.
        /// Throws when the coordinator was created without one.
        /// </summary>
        public IPayloadStore PayloadStore => _payloadStore
            ?? throw new InvalidOperationException("This coordinator was created without a payload store.");

        private bool _disposed;
        private bool _running;

        // ── Interceptor pipeline ────────────────────────────────────────────────

        /// <summary>
        /// Fluent pipeline builder. Register interceptors here before calling <see cref="StartAsync"/>.
        /// Call <see cref="BuildPipeline"/> once after all interceptors are registered,
        /// or let <see cref="StartAsync"/> build it automatically with defaults.
        /// </summary>
        public StreamPipelineBuilder Pipeline { get; } = new StreamPipelineBuilder();

        private ProducerInterceptorChain _producerChain;
        private ConsumerInterceptorChain _consumerChain;
        private StreamConsumerRuntime _consumerRuntime;
        private StreamBrokerAdminOperations _adminOperations;
        private StreamCoordinatorExtensionsRuntime _extensionsRuntime;

        // ── Quota enforcement (R3-P5-04 G-5 fix) ──────────────────────────────
        private RateLimiting.QuotaEnforcementService _quotaEnforcement;

        /// <summary>
        /// Optionally attach a quota enforcement service to enforce per-tenant resource limits.
        /// When set, publish and topic creation operations are checked against configured quotas.
        /// </summary>
        public void SetQuotaEnforcement(RateLimiting.QuotaEnforcementService service) => _quotaEnforcement = service;

        /// <summary>
        /// Builds the interceptor chains from the current <see cref="Pipeline"/> configuration.
        /// Called automatically by <see cref="StartAsync"/> if not already called.
        /// </summary>
        public void BuildPipeline()
        {
            var (prod, cons) = Pipeline.Build();
            _producerChain = prod;
            _consumerChain = cons;
        }

        // Lazy no-op chain accessors — avoids null-checks in hot paths
        private ProducerInterceptorChain ProducerChain => _producerChain ??= new StreamPipelineBuilder().Build().Producer;
        private ConsumerInterceptorChain ConsumerChain => _consumerChain ??= new StreamPipelineBuilder().Build().Consumer;
        private StreamConsumerRuntime ConsumerRuntime => _consumerRuntime ??= new StreamConsumerRuntime(
            _broker,
            _serializer,
            _idempotencyStore,
            _deadLetterWriter,
            _runtimeSubscriptionCoordinator,
            IncrementLocalCounter);
        private StreamBrokerAdminOperations AdminOperations => _adminOperations ??= new StreamBrokerAdminOperations(_adminClient);
        private StreamCoordinatorExtensionsRuntime ExtensionsRuntime => _extensionsRuntime ??=
            new StreamCoordinatorExtensionsRuntime(_broker, _serializer, _adminClient);

        public EventStreamingCoordinator(
            IBrokerAdapter broker,
            BeepStreamRuntimeServices runtimeServices,
            string instanceId = null,
            IBrokerAdminClient adminClient = null)
        {
            _broker = broker ?? throw new ArgumentNullException(nameof(broker));
            _runtimeServices = runtimeServices ?? throw new ArgumentNullException(nameof(runtimeServices));
            _serializer = runtimeServices.Serializer;
            _schemaRegistry = runtimeServices.SchemaRegistry;
            _idempotencyStore = runtimeServices.IdempotencyStore;
            _deadLetterWriter = runtimeServices.DeadLetterWriter;
            _outboxStore = runtimeServices.OutboxStore;
            _payloadStore = runtimeServices.PayloadStore;
            _leaderElection = runtimeServices.LeaderElection;
            _adminClient = adminClient;
            InstanceId = instanceId ?? Guid.NewGuid().ToString("N");
        }


        // ── Topic Registration ──────────────────────────────────────────────────

        public void RegisterTopic(TopicDescriptor descriptor)
        {
            ArgumentNullException.ThrowIfNull(descriptor);
            _topics[descriptor.ResolvedTopicName] = descriptor;
        }

        public bool TryGetTopic(string topicName, out TopicDescriptor descriptor) =>
            _topics.TryGetValue(topicName, out descriptor);

        public IEnumerable<TopicDescriptor> AllTopics => _topics.Values;

        // ── SLO Registration ────────────────────────────────────────────────────

        public void RegisterSloProfile(StreamSloProfile profile)
        {
            ArgumentNullException.ThrowIfNull(profile);
            var key = SloKey(profile.Topic, profile.ConsumerGroup);
            _sloProfiles[key] = profile;
        }

        private static string SloKey(string topic, string group) => $"{topic}::{group}";
    }
}
