using System;
using TheTechIdea.Beep.StreamandEvents.Models;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents;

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
        IEventSerializer serializer,
        IPayloadStore payloadStore,
        ITierMigrationService? tierMigrationService)
    {
        Node = node ?? throw new ArgumentNullException(nameof(node));
        StorageProvider = storageProvider ?? throw new ArgumentNullException(nameof(storageProvider));
        BrokerAdapter = brokerAdapter ?? throw new ArgumentNullException(nameof(brokerAdapter));
        Serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        PayloadStore = payloadStore ?? throw new ArgumentNullException(nameof(payloadStore));
        TierMigrationService = tierMigrationService;
    }

    public BeepStreamingNode Node { get; }
    public EventStreamingCoordinator Coordinator => Node.Coordinator;
    public IStreamStorageProvider StorageProvider { get; }
    public IBrokerAdapter BrokerAdapter { get; }
    public IEventSerializer Serializer { get; }
    public IPayloadStore PayloadStore { get; }
    public ITierMigrationService? TierMigrationService { get; }
}

/// <summary>
/// Shared host bootstrap for building a node runtime, including optional tiered storage.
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

        var hotStorage = options.StorageProvider ?? new InMemoryStorageProvider();
        var serializer = options.Serializer ?? new JsonEventSerializer();
        var schemaRegistry = options.SchemaRegistry ?? new InMemorySchemaRegistry();
        var idempotencyStore = options.IdempotencyStore ?? new InMemoryIdempotencyStore();
        var deadLetterWriter = options.DeadLetterWriter ?? new InMemoryDeadLetterWriter();
        var outboxStore = options.OutboxStore ?? new InMemoryOutboxStore();
        var leaderElection = options.LeaderElection ?? new InMemoryLeaderElection(new InMemoryDistributedLock());
        var payloadStore = options.PayloadStore ?? new InMemoryPayloadStore();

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
        var coordinator = new EventStreamingCoordinator(
            broker,
            serializer,
            schemaRegistry,
            idempotencyStore,
            deadLetterWriter,
            outboxStore,
            leaderElection,
            options.InstanceId,
            payloadStore);

        var node = new BeepStreamingNode(coordinator, new BeepStreamNodeConfig
        {
            NodeId = options.InstanceId,
            Role = options.Role
        });

        return new BeepStreamRuntime(node, storageProvider, broker, serializer, payloadStore, tierMigrationService);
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
}