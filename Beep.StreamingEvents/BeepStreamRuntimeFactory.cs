using System;
using System.IO;
using TheTechIdea.Beep.StreamandEvents.Models;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Canonical bundle of provider-backed runtime services for a single node.
/// This makes the active runtime composition explicit instead of leaving resolved services
/// scattered across options and partially consumed constructors.
/// </summary>
public sealed class BeepStreamRuntimeServices
{
    public BeepStreamRuntimeServices(
        IEventSerializer serializer,
        IEventSchemaRegistry? schemaRegistry = null,
        IIdempotencyStore? idempotencyStore = null,
        IDeadLetterWriter? deadLetterWriter = null,
        IOutboxStore? outboxStore = null,
        ILeaderElection? leaderElection = null,
        IPayloadStore? payloadStore = null,
        ICheckpointStore? checkpointStore = null,
        IEventStore? eventStore = null,
        ISagaStateStore<object>? sagaStateStore = null,
        IOffsetSeeker? offsetSeeker = null,
        ISchemaRegistry? schemaRegistryStore = null,
        IDistributedLock? distributedLock = null,
        IDlqReprocessor? dlqReprocessor = null,
        IConsumerLagMonitor? consumerLagMonitor = null,
        ITenantStreamRegistry? tenantStreamRegistry = null,
        ISnapshotStore<object>? snapshotStore = null)
    {
        Serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        SchemaRegistry = schemaRegistry;
        IdempotencyStore = idempotencyStore;
        DeadLetterWriter = deadLetterWriter;
        OutboxStore = outboxStore;
        LeaderElection = leaderElection;
        PayloadStore = payloadStore;
        CheckpointStore = checkpointStore;
        EventStore = eventStore;
        SagaStateStore = sagaStateStore;
        OffsetSeeker = offsetSeeker;
        SchemaRegistryStore = schemaRegistryStore;
        DistributedLock = distributedLock;
        DlqReprocessor = dlqReprocessor;
        ConsumerLagMonitor = consumerLagMonitor;
        TenantStreamRegistry = tenantStreamRegistry;
        SnapshotStore = snapshotStore;
    }

    public IEventSerializer Serializer { get; }
    public IEventSchemaRegistry? SchemaRegistry { get; }
    public IIdempotencyStore? IdempotencyStore { get; }
    public IDeadLetterWriter? DeadLetterWriter { get; }
    public IOutboxStore? OutboxStore { get; }
    public ILeaderElection? LeaderElection { get; }
    public IPayloadStore? PayloadStore { get; }
    public ICheckpointStore? CheckpointStore { get; }
    public IEventStore? EventStore { get; }
    public ISagaStateStore<object>? SagaStateStore { get; }
    public IOffsetSeeker? OffsetSeeker { get; }
    public ISchemaRegistry? SchemaRegistryStore { get; }
    public IDistributedLock? DistributedLock { get; }
    public IDlqReprocessor? DlqReprocessor { get; }
    public IConsumerLagMonitor? ConsumerLagMonitor { get; }
    public ITenantStreamRegistry? TenantStreamRegistry { get; }
    public ISnapshotStore<object>? SnapshotStore { get; }
}

/// <summary>
/// Fully constructed node runtime returned by <see cref="BeepStreamRuntimeFactory"/>.
/// Hosts can register the pieces they need without duplicating node/bootstrap logic.
/// </summary>
public sealed class BeepStreamRuntime
{
    public BeepStreamRuntime(
        BeepStreamingNode node,
        IStreamStorageProvider storageProvider,
        IBrokerAdapter brokerAdapter,
        BeepStreamRuntimeServices services,
        ITierMigrationService? tierMigrationService)
    {
        Node = node ?? throw new ArgumentNullException(nameof(node));
        StorageProvider = storageProvider ?? throw new ArgumentNullException(nameof(storageProvider));
        BrokerAdapter = brokerAdapter ?? throw new ArgumentNullException(nameof(brokerAdapter));
        Services = services ?? throw new ArgumentNullException(nameof(services));
        PayloadStore = services.PayloadStore ?? throw new ArgumentNullException(nameof(services));
        TierMigrationService = tierMigrationService;
    }

    public BeepStreamingNode Node { get; }
    public EventStreamingCoordinator Coordinator => Node.Coordinator;
    public IStreamStorageProvider StorageProvider { get; }
    public IBrokerAdapter BrokerAdapter { get; }
    public BeepStreamRuntimeServices Services { get; }
    public IEventSerializer Serializer => Services.Serializer;
    public IPayloadStore PayloadStore { get; }
    public ITierMigrationService? TierMigrationService { get; }
}

/// <summary>
/// Canonical factory for fully configured <see cref="BeepStreamRuntime"/> bundles.
/// <para>
/// Preferred over <see cref="BeepStreaming"/> for host applications because it:
/// <list type="bullet">
///   <item><description>Always returns a <see cref="BeepStreamRuntime"/> with all runtime services wired</description></item>
///   <item><description>Works identically for in-memory and storage-backed nodes</description></item>
///   <item><description>Is DI-friendly (register as singleton, inject where needed)</description></item>
/// </list>
/// </para>
/// <para>
/// <see cref="BeepStreaming"/> is still valid for samples and tests but does not return
/// a <see cref="BeepStreamRuntime"/> for in-memory paths.
/// </para>
/// </summary>
public static class BeepStreamRuntimeFactory
{
    public static BeepStreamRuntime Create(BeepStreamConfigFile streamConfig, string? instanceId = null)
    {
        ArgumentNullException.ThrowIfNull(streamConfig);

        var options = streamConfig.ToStreamingOptions();
        if (!string.IsNullOrWhiteSpace(instanceId))
            options.InstanceId = instanceId;

        BeepStreaming.ResolveProviders(options, streamConfig);
        return Create(options);
    }

    /// <summary>
    /// Canonical single-node runtime builder. Wires all concrete services from the given options.
    /// <para>
    /// <b>Caller responsibility:</b> If <paramref name="options"/> was built from a
    /// <see cref="BeepStreamConfigFile"/>, call <see cref="BeepStreaming.ResolveProviders"/>
    /// first so that string-based provider names are resolved to concrete instances.
    /// The <see cref="Create(BeepStreamConfigFile, string)"/> overload does this automatically.
    /// </para>
    /// </summary>
    public static BeepStreamRuntime Create(BeepStreamingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.InstanceId ??= $"beep-{Guid.NewGuid():N}"[..12];
        BeepStreaming.ValidateTieredStorageConfiguration(options);

        var hotStorage = options.StorageProvider ?? CreateDefaultStorage(options);
        options.StorageProvider ??= hotStorage;
        ApplyStorageAlignedDefaults(options, hotStorage);

        var payloadStore = options.PayloadStore ?? new InMemoryPayloadStore();
        var serializer = options.Serializer ?? new JsonEventSerializer();

        ITierMigrationService? tierMigrationService = null;
        IStreamStorageProvider storageProvider = hotStorage;
        var tieredOpts = options.TieredStorage;
        if (tieredOpts is { Enabled: true })
        {
            var tierConfig = BuildTieredStorageConfig(tieredOpts);
            var metadataBroker = new StorageBackedBrokerAdapter(hotStorage);
            var objectStore = BlobObjectStoreFactory.CreateTierObjectStore(tieredOpts, metadataBroker, serializer, payloadStore);

            tierMigrationService = new TierMigrationService(hotStorage, objectStore, tierConfig);
            storageProvider = new TieredReadRouter(hotStorage, tierMigrationService);
        }

        var broker = new StorageBackedBrokerAdapter(storageProvider);
        if (options.DlqReprocessor is FileDlqReprocessor fileDlqReprocessor)
            fileDlqReprocessor.BindReplayBroker(broker);

        var services = CreateRuntimeServices(options, broker);
        var coordinator = new EventStreamingCoordinator(broker, services, options.InstanceId);

        var node = new BeepStreamingNode(coordinator, new BeepStreamNodeConfig
        {
            NodeId = options.InstanceId,
            Role = options.Role
        });
        node.ClusterId = options.ClusterId;

        return new BeepStreamRuntime(node, storageProvider, broker, services, tierMigrationService);
    }

    internal static BeepStreamRuntimeServices CreateRuntimeServices(BeepStreamingOptions options, IBrokerAdapter broker)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(broker);

        BeepStreaming.ValidateRuntimeProviderConfiguration(options, broker);

        var distributedLock = options.DistributedLock ?? new InMemoryDistributedLock();
        var leaderElection = options.LeaderElection ?? new InMemoryLeaderElection(distributedLock);

        IConsumerLagMonitor? consumerLagMonitor = options.ConsumerLagMonitor;
        if (consumerLagMonitor is null && broker is InMemoryBrokerAdapter inMemoryBroker)
            consumerLagMonitor = new InMemoryLagMonitor(inMemoryBroker);

        return new BeepStreamRuntimeServices(
            serializer: options.Serializer ?? new JsonEventSerializer(),
            schemaRegistry: options.SchemaRegistry ?? new InMemorySchemaRegistry(),
            idempotencyStore: options.IdempotencyStore ?? new InMemoryIdempotencyStore(),
            deadLetterWriter: options.DeadLetterWriter ?? new InMemoryDeadLetterWriter(),
            outboxStore: options.OutboxStore ?? new InMemoryOutboxStore(),
            leaderElection: leaderElection,
            payloadStore: options.PayloadStore ?? new InMemoryPayloadStore(),
            checkpointStore: options.CheckpointStore ?? new InMemoryCheckpointStore(),
            eventStore: options.EventStore ?? new InMemoryEventStore(),
            sagaStateStore: options.SagaStateStore ?? new InMemorySagaStateStore<object>(),
            offsetSeeker: options.OffsetSeeker ?? new InMemoryOffsetSeeker(),
            schemaRegistryStore: options.SchemaRegistryStore ?? new InMemoryStreamSchemaRegistry(),
            distributedLock: distributedLock,
            dlqReprocessor: options.DlqReprocessor ?? new InMemoryDlqReprocessor(),
            consumerLagMonitor: consumerLagMonitor,
            tenantStreamRegistry: options.TenantStreamRegistry ?? new InMemoryTenantRegistry(),
            snapshotStore: options.SnapshotStore ?? new InMemorySnapshotStore<object>());
    }

    private static TieredStorageConfig BuildTieredStorageConfig(TieredStorageOptions tier)
    {
        var defaultProvider = BlobObjectStoreFactory.NormalizeProviderName(tier.ObjectStoreProviderName);

        return new TieredStorageConfig
        {
            Enabled = true,
            Warm = new TierConfig
            {
                Level = TierLevel.Warm,
                AgeThreshold = ToTimeSpan(tier.WarmAgeThresholdMs, TimeSpan.FromHours(1)),
                ProviderName = defaultProvider,
                BucketName = "warm",
                CompressOnMigrate = tier.CompressOnMigrate,
            },
            Cold = new TierConfig
            {
                Level = TierLevel.Cold,
                AgeThreshold = ToTimeSpan(tier.ColdAgeThresholdMs, TimeSpan.FromHours(24)),
                ProviderName = BlobObjectStoreFactory.NormalizeProviderName(tier.ColdProviderName, defaultProvider),
                BucketName = string.IsNullOrWhiteSpace(tier.ColdBucket) ? "cold" : tier.ColdBucket,
                CompressOnMigrate = tier.CompressOnMigrate,
            },
            Archive = tier.ArchiveAgeThresholdMs.HasValue || !string.IsNullOrWhiteSpace(tier.ArchiveProviderName) || !string.IsNullOrWhiteSpace(tier.ArchiveBucket)
                ? new TierConfig
                {
                    Level = TierLevel.Archive,
                    AgeThreshold = ToTimeSpan(tier.ArchiveAgeThresholdMs, TimeSpan.FromDays(7)),
                    ProviderName = BlobObjectStoreFactory.NormalizeProviderName(tier.ArchiveProviderName, defaultProvider),
                    BucketName = string.IsNullOrWhiteSpace(tier.ArchiveBucket) ? "archive" : tier.ArchiveBucket,
                    CompressOnMigrate = tier.CompressOnMigrate,
                }
                : null,
            MaxConcurrentMigrations = tier.MaxConcurrentMigrations ?? 4,
            MigrationInterval = ToTimeSpan(tier.MigrationIntervalMs, TimeSpan.FromMinutes(15)),
            VerifyAfterMigration = tier.VerifyAfterMigration,
        };
    }

    private static TimeSpan ToTimeSpan(long? milliseconds, TimeSpan fallback)
    {
        if (milliseconds.HasValue && milliseconds.Value > 0)
            return TimeSpan.FromMilliseconds(milliseconds.Value);

        return fallback;
    }

    private static IStreamStorageProvider CreateDefaultStorage(BeepStreamingOptions options)
    {
        if (UsesExplicitInMemoryStorage(options))
            return new InMemoryStorageProvider();

        return CreateDefaultFileStorage();
    }

    private static bool UsesExplicitInMemoryStorage(BeepStreamingOptions options)
        => options.StorageProvider is null
            && !string.IsNullOrWhiteSpace(options.StorageProviderName)
            && BeepStreaming.NormalizeProviderName(options.StorageProviderName) == "memory";

    private static IStreamStorageProvider CreateDefaultFileStorage()
    {
        var dataDir = Environment.GetEnvironmentVariable("BEEP_DATA_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BeepStreaming", "data");
        Directory.CreateDirectory(dataDir);
        return new FileBasedStorageProvider(dataDir);
    }

    private static void ApplyStorageAlignedDefaults(BeepStreamingOptions options, IStreamStorageProvider hotStorage)
    {
        if (hotStorage is not FileBasedStorageProvider fileStorage)
            return;

        if (string.IsNullOrWhiteSpace(options.StorageProviderName))
            options.StorageProviderName = "file";

        var fileConfig = new BeepStreamConfigFile();
        fileConfig.SetStorageProviderConfiguration("file", fileStorage.DataDirectory);
        var fileFactory = new FileProviderFactory();

        if (options.IdempotencyStore is null && string.IsNullOrWhiteSpace(options.IdempotencyProviderName))
        {
            options.IdempotencyProviderName = "file";
            options.IdempotencyStore = fileFactory.CreateIdempotencyStore(fileConfig);
        }

        if (options.DeadLetterWriter is null && string.IsNullOrWhiteSpace(options.DeadLetterProviderName))
        {
            options.DeadLetterProviderName = "file";
            options.DeadLetterWriter = fileFactory.CreateDeadLetterWriter(fileConfig);
        }

        if (options.OutboxStore is null && string.IsNullOrWhiteSpace(options.OutboxProviderName))
        {
            options.OutboxProviderName = "file";
            options.OutboxStore = fileFactory.CreateOutboxStore(fileConfig);
        }

        if (options.LeaderElection is null && string.IsNullOrWhiteSpace(options.LeaderElectionProviderName))
        {
            options.LeaderElectionProviderName = "file";
            options.LeaderElection = fileFactory.CreateLeaderElection(fileConfig);
        }

        if (options.CheckpointStore is null && string.IsNullOrWhiteSpace(options.CheckpointProviderName))
        {
            options.CheckpointProviderName = "file";
            options.CheckpointStore = fileFactory.CreateCheckpointStore(fileConfig);
        }

        if (options.EventStore is null && string.IsNullOrWhiteSpace(options.EventStoreProviderName))
        {
            options.EventStoreProviderName = "file";
            options.EventStore = fileFactory.CreateEventStore(fileConfig);
        }

        if (options.PayloadStore is null && string.IsNullOrWhiteSpace(options.PayloadStoreProviderName))
        {
            options.PayloadStoreProviderName = "file";
            options.PayloadStore = fileFactory.CreatePayloadStore(fileConfig);
        }

        if (options.SagaStateStore is null && string.IsNullOrWhiteSpace(options.SagaStoreProviderName))
        {
            options.SagaStoreProviderName = "file";
            options.SagaStateStore = fileFactory.CreateSagaStateStore(fileConfig);
        }

        if (options.OffsetSeeker is null && string.IsNullOrWhiteSpace(options.OffsetSeekerProviderName))
        {
            options.OffsetSeekerProviderName = "file";
            options.OffsetSeeker = fileFactory.CreateOffsetSeeker(fileConfig);
        }

        if (options.SchemaRegistryStore is null && string.IsNullOrWhiteSpace(options.SchemaRegistryProviderName))
        {
            options.SchemaRegistryProviderName = "file";
            options.SchemaRegistryStore = fileFactory.CreateSchemaRegistry(fileConfig);
        }

        if (options.DistributedLock is null && string.IsNullOrWhiteSpace(options.DistributedLockProviderName))
        {
            options.DistributedLockProviderName = "file";
            options.DistributedLock = fileFactory.CreateDistributedLock(fileConfig);
        }

        if (options.DlqReprocessor is null && string.IsNullOrWhiteSpace(options.DlqReprocessorProviderName))
        {
            options.DlqReprocessorProviderName = "file";
            options.DlqReprocessor = fileFactory.CreateDlqReprocessor(fileConfig);
        }

        if (options.TenantStreamRegistry is null && string.IsNullOrWhiteSpace(options.TenantRegistryProviderName))
        {
            options.TenantRegistryProviderName = "file";
            options.TenantStreamRegistry = fileFactory.CreateTenantStreamRegistry(fileConfig);
        }

        if (options.SnapshotStore is null && string.IsNullOrWhiteSpace(options.SnapshotStoreProviderName))
        {
            options.SnapshotStoreProviderName = "file";
            options.SnapshotStore = fileFactory.CreateSnapshotStore(fileConfig);
        }
    }
}