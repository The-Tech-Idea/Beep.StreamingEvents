using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Top-level factory for creating streaming instances.
    /// The primary entry point — one line to create a single node, one line to create a cluster.
    /// </summary>
    public static class BeepStreaming
    {
        // ── Single-node factories ─────────────────────────────────────────────

        /// <summary>
        /// Create a single-node in-memory streaming instance.
        /// Uses InMemoryBrokerAdapter + all InMemory implementations.
        /// Ideal for development, testing, and single-process scenarios.
        /// </summary>
        public static IBeepStreamNode CreateInMemory(string instanceId = null)
        {
            instanceId ??= $"beep-{Guid.NewGuid():N}"[..12];
            return CreateInMemory(new BeepStreamingOptions { InstanceId = instanceId });
        }

        /// <summary>
        /// Create a single-node in-memory streaming instance with options.
        /// Any dependency left null in <paramref name="options"/> defaults to its InMemory implementation.
        /// </summary>
        public static IBeepStreamNode CreateInMemory(BeepStreamingOptions options)
        {
            options ??= new BeepStreamingOptions();
            options.InstanceId ??= $"beep-{Guid.NewGuid():N}"[..12];

            var broker = new InMemoryBrokerAdapter();
            var coordinator = BuildCoordinator(broker, adminClient: null, options);

            var config = new BeepStreamNodeConfig
            {
                NodeId = options.InstanceId,
                Role = options.Role
            };

            return new BeepStreamingNode(coordinator, config);
        }

        /// <summary>
        /// Create a single-node with a custom broker adapter (e.g., gRPC, Kafka bridge).
        /// Uses the custom broker + InMemory defaults for remaining dependencies.
        /// </summary>
        public static IBeepStreamNode CreateCustom(
            IBrokerAdapter brokerAdapter,
            IBrokerAdminClient adminClient = null,
            BeepStreamingOptions options = null)
        {
            if (brokerAdapter == null) throw new ArgumentNullException(nameof(brokerAdapter));

            options ??= new BeepStreamingOptions();
            options.InstanceId ??= $"beep-{Guid.NewGuid():N}"[..12];

            var coordinator = BuildCoordinator(brokerAdapter, adminClient, options);

            var config = new BeepStreamNodeConfig
            {
                NodeId = options.InstanceId,
                Role = options.Role
            };

            return new BeepStreamingNode(coordinator, config);
        }

        // ── Config-file factories ─────────────────────────────────────────────

        /// <summary>
        /// Create a single-node instance from a .properties configuration file.
        /// Reads per-concern provider keys (<c>storage.provider</c>, <c>idempotency.provider</c>, etc.)
        /// and resolves them to concrete implementations.
        /// Backward-compatible with the legacy <c>storage.type</c> key.
        /// </summary>
        public static IBeepStreamNode CreateFromConfig(string configFilePath)
        {
            var config = BeepStreamConfigFile.Load(configFilePath);
            var options = config.ToStreamingOptions();

            // Resolve provider names → concrete instances
            ResolveProviders(options, config);

            if (options.TieredStorage is { Enabled: true } || options.StorageProvider != null)
                return BeepStreamRuntimeFactory.Create(config).Node;

            return CreateInMemory(options);
        }

        /// <summary>
        /// Create a cluster from a .properties configuration file.
        /// </summary>
        public static IBeepStreamCluster CreateClusterFromConfig(string configFilePath)
        {
            var config = BeepStreamConfigFile.Load(configFilePath);
            return CreateCluster(config.ToClusterConfig());
        }

        /// <summary>
        /// Create a cluster from a <see cref="BeepStreamConfigFile"/> instance.
        /// </summary>
        public static IBeepStreamCluster CreateClusterFromConfig(BeepStreamConfigFile config)
        {
            return CreateCluster(config.ToClusterConfig());
        }

        // ── Storage-backed factories ──────────────────────────────────────────

        /// <summary>
        /// Create a single-node streaming instance backed by a persistent storage provider.
        /// A <see cref="StorageBackedBrokerAdapter"/> is automatically created from the provider.
        /// </summary>
        public static IBeepStreamNode CreateWithStorage(
            IStreamStorageProvider storageProvider,
            BeepStreamingOptions options = null)
        {
            if (storageProvider == null) throw new ArgumentNullException(nameof(storageProvider));

            options ??= new BeepStreamingOptions();
            options.InstanceId ??= $"beep-{Guid.NewGuid():N}"[..12];
            options.StorageProvider = storageProvider;

            return BeepStreamRuntimeFactory.Create(options).Node;
        }

        /// <summary>
        /// Create a product-facing object store bound to the given node.
        /// The node must be a <see cref="BeepStreamingNode"/> so the underlying coordinator can be used.
        /// </summary>
        public static IBeepObjectStore CreateObjectStore(IBeepStreamNode node, string bucketName)
        {
            ArgumentNullException.ThrowIfNull(node);
            return CreateObjectStore(node, new ObjectBucketConfig { BucketName = bucketName });
        }

        /// <summary>
        /// Create a product-facing object store bound to the given node using the supplied bucket configuration.
        /// </summary>
        public static IBeepObjectStore CreateObjectStore(IBeepStreamNode node, ObjectBucketConfig config)
        {
            ArgumentNullException.ThrowIfNull(node);

            if (node is not BeepStreamingNode concreteNode)
                throw new ArgumentException(
                    $"{nameof(CreateObjectStore)} requires a {nameof(BeepStreamingNode)} created by BeepStreaming so the coordinator services are available.",
                    nameof(node));

            return CreateObjectStore(concreteNode.Coordinator, config);
        }

        /// <summary>
        /// Create a product-facing object store directly from a coordinator.
        /// </summary>
        public static IBeepObjectStore CreateObjectStore(EventStreamingCoordinator coordinator, string bucketName)
        {
            ArgumentNullException.ThrowIfNull(coordinator);
            return CreateObjectStore(coordinator, new ObjectBucketConfig { BucketName = bucketName });
        }

        /// <summary>
        /// Create a product-facing object store directly from a coordinator using the supplied bucket configuration.
        /// </summary>
        public static IBeepObjectStore CreateObjectStore(EventStreamingCoordinator coordinator, ObjectBucketConfig config)
        {
            ArgumentNullException.ThrowIfNull(coordinator);
            ArgumentNullException.ThrowIfNull(config);

            return BeepObjectStoreFactory.Create(
                coordinator.Broker,
                coordinator.Serializer,
                coordinator.PayloadStore,
                config);
        }

        /// <summary>
        /// Create a product-facing object store over a lower-level blob provider.
        /// This keeps the richer object-store API available even when the backing store
        /// is provider native instead of claim-check based.
        /// </summary>
        public static IBeepObjectStore CreateObjectStore(IBlobObjectStore blobObjectStore, string bucketName)
        {
            ArgumentNullException.ThrowIfNull(blobObjectStore);
            return CreateObjectStore(blobObjectStore, new ObjectBucketConfig { BucketName = bucketName });
        }

        /// <summary>
        /// Create a product-facing object store over a lower-level blob provider using the supplied bucket configuration.
        /// </summary>
        public static IBeepObjectStore CreateObjectStore(IBlobObjectStore blobObjectStore, ObjectBucketConfig config)
        {
            ArgumentNullException.ThrowIfNull(blobObjectStore);
            ArgumentNullException.ThrowIfNull(config);
            return BeepObjectStoreFactory.Create(blobObjectStore, config);
        }

        // ── Cluster factories ─────────────────────────────────────────────────

        /// <summary>
        /// Create a multi-node cluster with a custom coordinator factory.
        /// Full control over how each node's <see cref="EventStreamingCoordinator"/> is created.
        /// </summary>
        public static IBeepStreamCluster CreateCluster(
            BeepStreamClusterConfig config,
            Func<BeepStreamNodeConfig, EventStreamingCoordinator> coordinatorFactory,
            ILeaderElection leaderElection = null)
        {
            return new BeepStreamingCluster(config, coordinatorFactory, leaderElection);
        }

        /// <summary>
        /// Create a multi-node cluster with a custom node-coordinator factory.
        /// This avoids forcing cluster composition through the concrete
        /// <see cref="EventStreamingCoordinator"/> type.
        /// </summary>
        public static IBeepStreamCluster CreateCluster(
            BeepStreamClusterConfig config,
            Func<BeepStreamNodeConfig, IStreamNodeCoordinator> coordinatorFactory,
            ILeaderElection leaderElection = null)
        {
            return new BeepStreamingCluster(config, coordinatorFactory, leaderElection);
        }

        /// <summary>
        /// Create a multi-node cluster using InMemory implementations for each node.
        /// Ideal for testing or when no custom broker is needed.
        /// </summary>
        public static IBeepStreamCluster CreateCluster(BeepStreamClusterConfig config)
        {
            var leaderElection = new InMemoryLeaderElection(new InMemoryDistributedLock());

            Func<BeepStreamNodeConfig, EventStreamingCoordinator> factory = nodeConfig =>
            {
                var broker = new InMemoryBrokerAdapter();
                return BuildCoordinator(broker, adminClient: null, options: null, nodeConfig.NodeId);
            };

            return new BeepStreamingCluster(config, factory, leaderElection);
        }

        /// <summary>
        /// Create a multi-node in-memory cluster for testing.
        /// Quick helper that creates <paramref name="nodeCount"/> in-memory nodes.
        /// </summary>
        public static IBeepStreamCluster CreateInMemoryCluster(
            int nodeCount = 3,
            int replicationFactor = 2,
            string clusterId = null)
        {
            clusterId ??= $"cluster-{Guid.NewGuid():N}"[..12];

            var nodes = new List<BeepStreamNodeConfig>();
            for (int i = 0; i < nodeCount; i++)
            {
                nodes.Add(new BeepStreamNodeConfig
                {
                    NodeId = $"{clusterId}-node-{i}",
                    Role = i == 0 ? NodeRole.ControllerBroker : NodeRole.Broker
                });
            }

            var config = new BeepStreamClusterConfig
            {
                ClusterId = clusterId,
                MinNodes = 1,
                InitialNodes = nodes,
                Replication = new ReplicationConfig
                {
                    ReplicationFactor = replicationFactor,
                    MinInSyncReplicas = Math.Max(1, replicationFactor - 1),
                    DefaultAcks = AcksMode.Leader
                }
            };

            return CreateCluster(config);
        }

        // ── Internal helper ───────────────────────────────────────────────────

        private static EventStreamingCoordinator BuildCoordinator(
            IBrokerAdapter broker,
            IBrokerAdminClient adminClient,
            BeepStreamingOptions options,
            string instanceIdOverride = null)
        {
            var instanceId = instanceIdOverride ?? options?.InstanceId;
            var serializer = options?.Serializer ?? new JsonEventSerializer();
            var schemaRegistry = options?.SchemaRegistry ?? new InMemorySchemaRegistry();
            var idempotencyStore = options?.IdempotencyStore ?? new InMemoryIdempotencyStore();
            var deadLetterWriter = options?.DeadLetterWriter ?? new InMemoryDeadLetterWriter();
            var outboxStore = options?.OutboxStore ?? new InMemoryOutboxStore();
            var leaderElection = options?.LeaderElection
                                 ?? new InMemoryLeaderElection(new InMemoryDistributedLock());

            return new EventStreamingCoordinator(
                broker,
                serializer,
                schemaRegistry,
                idempotencyStore,
                deadLetterWriter,
                outboxStore,
                leaderElection,
                instanceId,
                options?.PayloadStore,
                adminClient);
        }

        // ── Provider registration ─────────────────────────────────────────────

        /// <summary>
        /// Registered provider factories, keyed by normalised provider name.
        /// Provider packages self-register via <c>[ModuleInitializer]</c> on assembly load.
        /// </summary>
        private static readonly ConcurrentDictionary<string, IBeepStreamProviderFactory> _providerFactories
            = new(StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> PlannedProviderNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "redis", "sqlserver", "postgres"
        };

        static BeepStreaming()
        {
            // Register built-in File provider
            _providerFactories["file"] = new FileProviderFactory();
        }

        /// <summary>
        /// Registers a provider factory under <paramref name="providerName"/>.
        /// Called automatically by provider packages via <c>[ModuleInitializer]</c>.
        /// </summary>
        public static void RegisterProviderFactory(string providerName, IBeepStreamProviderFactory factory)
        {
            if (string.IsNullOrWhiteSpace(providerName)) throw new ArgumentNullException(nameof(providerName));
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            _providerFactories[NormalizeProviderName(providerName)] = factory;
        }

        /// <summary>Returns the currently registered provider names (plus built-in "memory" and "file").</summary>
        public static IReadOnlyCollection<string> RegisteredProviders
            => new[] { "memory", "file" }.Concat(_providerFactories.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        /// <summary>Normalises a provider name: null/empty → "memory", "inmemory" → "memory".</summary>
        internal static string NormalizeProviderName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "memory";
            name = name.Trim().ToLowerInvariant();
            return name == "inmemory" ? "memory" : name;
        }

        /// <summary>
        /// Validates that <paramref name="providerName"/> is known (built-in, registered, or planned).
        /// </summary>
        internal static void ValidateProviderName(string concern, string providerName)
        {
            if (providerName == "memory") return;
            if (_providerFactories.ContainsKey(providerName)) return;

            if (PlannedProviderNames.Contains(providerName))
                throw new NotSupportedException(
                    $"Provider '{providerName}' for {concern} is planned but not yet available. " +
                    $"Add the Beep.StreamingEvents.{providerName} NuGet package to your project.");

            throw new ArgumentException(
                $"Unknown provider '{providerName}' for {concern}. " +
                $"Registered: {string.Join(", ", RegisteredProviders.OrderBy(n => n))}. " +
                $"Planned: {string.Join(", ", PlannedProviderNames.OrderBy(n => n))}");
        }

        /// <summary>
        /// Resolve per-concern provider names in <paramref name="options"/> to concrete instances.
        /// Only creates instances when the corresponding interface property is still null.
        /// </summary>
        public static void ResolveProviders(BeepStreamingOptions options, BeepStreamConfigFile config = null)
        {
            if (options == null) return;
            var cfg = config ?? new BeepStreamConfigFile();

            ResolveConcern("storage",         options.StorageProviderName,
                () => options.StorageProvider,      v => options.StorageProvider = v,
                (f, c) => f.CreateStorageProvider(c), cfg);

            ResolveConcern("checkpoint",      options.CheckpointProviderName,
                () => options.CheckpointStore,      v => options.CheckpointStore = v,
                (f, c) => f.CreateCheckpointStore(c), cfg);

            ResolveConcern("idempotency",     options.IdempotencyProviderName,
                () => options.IdempotencyStore,     v => options.IdempotencyStore = v,
                (f, c) => f.CreateIdempotencyStore(c), cfg);

            ResolveConcern("dlq",             options.DeadLetterProviderName,
                () => options.DeadLetterWriter,     v => options.DeadLetterWriter = v,
                (f, c) => f.CreateDeadLetterWriter(c), cfg);

            ResolveConcern("outbox",          options.OutboxProviderName,
                () => options.OutboxStore,          v => options.OutboxStore = v,
                (f, c) => f.CreateOutboxStore(c), cfg);

            ResolveConcern("dlq.reprocessor", options.DlqReprocessorProviderName,
                () => options.DlqReprocessor,       v => options.DlqReprocessor = v,
                (f, c) => f.CreateDlqReprocessor(c), cfg);

            ResolveConcern("leader.election", options.LeaderElectionProviderName,
                () => options.LeaderElection,       v => options.LeaderElection = v,
                (f, c) => f.CreateLeaderElection(c), cfg);

            ResolveConcern("event.store",     options.EventStoreProviderName,
                () => options.EventStore,           v => options.EventStore = v,
                (f, c) => f.CreateEventStore(c), cfg);

            ResolveConcern("payload.store",   options.PayloadStoreProviderName,
                () => options.PayloadStore,         v => options.PayloadStore = v,
                (f, c) => f.CreatePayloadStore(c), cfg);

            ResolveConcern("saga.store",      options.SagaStoreProviderName,
                () => options.SagaStateStore,       v => options.SagaStateStore = v,
                (f, c) => f.CreateSagaStateStore(c), cfg);

            ResolveConcern("offset.seeker",   options.OffsetSeekerProviderName,
                () => options.OffsetSeeker,         v => options.OffsetSeeker = v,
                (f, c) => f.CreateOffsetSeeker(c), cfg);

            ResolveConcern("schema.registry", options.SchemaRegistryProviderName,
                () => options.SchemaRegistryStore,  v => options.SchemaRegistryStore = v,
                (f, c) => f.CreateSchemaRegistry(c), cfg);

            ResolveConcern("lock",            options.DistributedLockProviderName,
                () => options.DistributedLock,      v => options.DistributedLock = v,
                (f, c) => f.CreateDistributedLock(c), cfg);

            ResolveConcern("lag.monitor",     options.ConsumerLagMonitorProviderName,
                () => options.ConsumerLagMonitor,   v => options.ConsumerLagMonitor = v,
                (f, c) => f.CreateConsumerLagMonitor(c), cfg);

            ResolveConcern("tenant.registry", options.TenantRegistryProviderName,
                () => options.TenantStreamRegistry, v => options.TenantStreamRegistry = v,
                (f, c) => f.CreateTenantStreamRegistry(c), cfg);

            ResolveConcern("snapshot.store",  options.SnapshotStoreProviderName,
                () => options.SnapshotStore,        v => options.SnapshotStore = v,
                (f, c) => f.CreateSnapshotStore(c), cfg);
        }

        /// <summary>
        /// Resolves a single concern via its registered factory.
        /// Skips if already set, if name is "memory", or if factory returns null.
        /// </summary>
        private static void ResolveConcern<T>(
            string concern, string rawName,
            Func<T> getter, Action<T> setter,
            Func<IBeepStreamProviderFactory, BeepStreamConfigFile, T?> factoryMethod,
            BeepStreamConfigFile cfg) where T : class
        {
            if (getter() != null) return;
            var name = NormalizeProviderName(rawName);
            if (name == "memory") return;
            ValidateProviderName(concern, name);
            var factory = _providerFactories[name];
            var instance = factoryMethod(factory, cfg);
            if (instance != null) setter(instance);
        }

        // ── Admin plane ───────────────────────────────────────────────────────

        /// <summary>
        /// Creates an <see cref="INodeAdminManager"/> that can register, remove, and
        /// configure nodes programmatically, persisting all changes to
        /// <c>beep-node-{nodeId}.json</c> files in <paramref name="configDirectory"/>.
        /// <para>
        /// The generated config files are in the same JSON format that demo nodes read
        /// at startup via <c>IConfiguration.AddJsonFile</c>, so an admin can prepare a
        /// full cluster on disk before any node process is launched.
        /// </para>
        /// </summary>
        /// <param name="configDirectory">
        /// Root directory for the <see cref="JsonFileNodeRepository"/> backing store.
        /// Defaults to <c>./config</c> relative to the current working directory.
        /// Ignored if a custom <paramref name="repository"/> is supplied.
        /// </param>
        /// <param name="repository">
        /// Optional pre-configured repository. When <see langword="null"/> a
        /// <see cref="JsonFileNodeRepository"/> rooted at <paramref name="configDirectory"/>
        /// is created automatically.
        /// </param>
        public static INodeAdminManager CreateAdminManager(
            string? configDirectory = null,
            INodeRepository? repository = null)
        {
            var repoOptions = new NodeRepositoryOptions
            {
                ConfigDirectory = configDirectory
                    ?? System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "config")
            };
            var repo = repository ?? new JsonFileNodeRepository(
                Microsoft.Extensions.Options.Options.Create(repoOptions));
            return new NodeAdminManager(repo);
        }

        /// <summary>Returns the effective provider map for startup diagnostics and logging.</summary>
        public static Dictionary<string, string> GetEffectiveProviderMap(BeepStreamingOptions options)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["storage"]           = NormalizeProviderName(options?.StorageProviderName),
                ["checkpoint"]        = NormalizeProviderName(options?.CheckpointProviderName),
                ["idempotency"]       = NormalizeProviderName(options?.IdempotencyProviderName),
                ["dlq"]               = NormalizeProviderName(options?.DeadLetterProviderName),
                ["dlq.reprocessor"]   = NormalizeProviderName(options?.DlqReprocessorProviderName),
                ["outbox"]            = NormalizeProviderName(options?.OutboxProviderName),
                ["event.store"]       = NormalizeProviderName(options?.EventStoreProviderName),
                ["payload.store"]     = NormalizeProviderName(options?.PayloadStoreProviderName),
                ["saga.store"]        = NormalizeProviderName(options?.SagaStoreProviderName),
                ["offset.seeker"]     = NormalizeProviderName(options?.OffsetSeekerProviderName),
                ["schema.registry"]   = NormalizeProviderName(options?.SchemaRegistryProviderName),
                ["lock"]              = NormalizeProviderName(options?.DistributedLockProviderName),
                ["leader.election"]   = NormalizeProviderName(options?.LeaderElectionProviderName),
                ["lag.monitor"]       = NormalizeProviderName(options?.ConsumerLagMonitorProviderName),
                ["tenant.registry"]   = NormalizeProviderName(options?.TenantRegistryProviderName),
                ["snapshot.store"]    = NormalizeProviderName(options?.SnapshotStoreProviderName),
            };
        }
    }
}
