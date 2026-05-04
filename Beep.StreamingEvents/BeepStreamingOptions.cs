using System;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Configuration options for a single streaming node created via <see cref="BeepStreaming"/>.
    /// <para>
    /// <b>Usage note:</b> When passing this to <c>BeepStreamRuntimeFactory.Create(options)</c>,
    /// string-based provider names (<c>*ProviderName</c>) must be resolved to concrete instances
    /// via <c>BeepStreaming.ResolveProviders(options)</c> first. The <c>Create(BeepStreamConfigFile)</c>
    /// overload handles this automatically.
    /// </para>
    /// </summary>
    public sealed class BeepStreamingOptions
    {
        /// <summary>Unique instance identifier. Auto-generated if null.</summary>
        public string InstanceId { get; set; }

        /// <summary>
        /// Optional cluster identifier for the runtime node.
        /// This is populated from <c>cluster.id</c> when the runtime is created from canonical config.
        /// </summary>
        public string ClusterId { get; set; }

        /// <summary>
        /// Node role for this instance. Default: <see cref="NodeRole.ControllerBroker"/>.
        /// Set to <see cref="NodeRole.Broker"/> for data-only nodes in a multi-node cluster.
        /// </summary>
        public NodeRole Role { get; set; } = NodeRole.ControllerBroker;

        /// <summary>Custom event serializer. Uses <see cref="JsonEventSerializer"/> if null.</summary>
        public IEventSerializer Serializer { get; set; }

        /// <summary>Custom schema registry. Uses <see cref="InMemorySchemaRegistry"/> if null.</summary>
        public IEventSchemaRegistry SchemaRegistry { get; set; }

        /// <summary>Custom idempotency store. Uses <see cref="InMemoryIdempotencyStore"/> if null.</summary>
        public IIdempotencyStore IdempotencyStore { get; set; }

        /// <summary>Custom dead letter writer. Uses <see cref="InMemoryDeadLetterWriter"/> if null.</summary>
        public IDeadLetterWriter DeadLetterWriter { get; set; }

        /// <summary>Custom outbox store. Uses <see cref="InMemoryOutboxStore"/> if null.</summary>
        public IOutboxStore OutboxStore { get; set; }

        /// <summary>Custom leader election. Uses <see cref="InMemoryLeaderElection"/> if null.</summary>
        public ILeaderElection LeaderElection { get; set; }

        /// <summary>Custom storage provider. When set, a <see cref="StorageBackedBrokerAdapter"/> wraps it as the broker.</summary>
        public IStreamStorageProvider StorageProvider { get; set; }

        /// <summary>Custom checkpoint store. Uses <see cref="InMemoryCheckpointStore"/> if null.</summary>
        public ICheckpointStore CheckpointStore { get; set; }

        /// <summary>Custom event store. Uses <see cref="InMemoryEventStore"/> if null.</summary>
        public IEventStore EventStore { get; set; }

        /// <summary>Custom payload store. Uses <see cref="InMemoryPayloadStore"/> if null.</summary>
        public IPayloadStore PayloadStore { get; set; }

        /// <summary>Custom saga state store. Uses <see cref="InMemorySagaStateStore{T}"/> if null.</summary>
        public ISagaStateStore<object> SagaStateStore { get; set; }

        /// <summary>Custom offset seeker. Uses <see cref="InMemoryOffsetSeeker"/> if null.</summary>
        public IOffsetSeeker OffsetSeeker { get; set; }

        /// <summary>Custom schema registry store (persistence). Distinct from <see cref="SchemaRegistry"/> (runtime).</summary>
        public ISchemaRegistry SchemaRegistryStore { get; set; }

        /// <summary>Custom distributed lock. Uses <see cref="InMemoryDistributedLock"/> if null.</summary>
        public IDistributedLock DistributedLock { get; set; }

        /// <summary>Custom DLQ reprocessor. Uses <see cref="InMemoryDlqReprocessor"/> if null.</summary>
        public IDlqReprocessor DlqReprocessor { get; set; }

        /// <summary>Custom consumer lag monitor. Uses <see cref="InMemoryLagMonitor"/> if null.</summary>
        public IConsumerLagMonitor ConsumerLagMonitor { get; set; }

        /// <summary>Custom tenant stream registry. Uses <see cref="InMemoryTenantStreamRegistry"/> if null.</summary>
        public ITenantStreamRegistry TenantStreamRegistry { get; set; }

        /// <summary>Custom snapshot store. Uses InMemory fallback if null.</summary>
        public ISnapshotStore<object> SnapshotStore { get; set; }

        // ── Per-concern provider names (resolved from config) ─────────────────

        /// <summary>
        /// Storage provider name. Supported: <c>memory</c>, <c>file</c>, <c>sqlite</c>, <c>litedb</c>.
        /// Planned: <c>redis</c>, <c>sqlserver</c>, <c>postgres</c>.
        /// Null or empty preserves the bootstrap default. <see cref="BeepStreaming.CreateInMemory(string)"/>
        /// is the explicit in-memory path; the generic single-node bootstrap defaults to durable file-backed storage.
        /// Backward-compatible with <c>storage.type</c> config key.
        /// </summary>
        public string StorageProviderName { get; set; }

        /// <summary>Idempotency store provider name.</summary>
        public string IdempotencyProviderName { get; set; }

        /// <summary>Dead-letter writer provider name.</summary>
        public string DeadLetterProviderName { get; set; }

        /// <summary>Outbox store provider name.</summary>
        public string OutboxProviderName { get; set; }

        /// <summary>Checkpoint store provider name.</summary>
        public string CheckpointProviderName { get; set; }

        /// <summary>Leader election provider name.</summary>
        public string LeaderElectionProviderName { get; set; }

        /// <summary>Event store provider name.</summary>
        public string EventStoreProviderName { get; set; }

        /// <summary>Payload store provider name.</summary>
        public string PayloadStoreProviderName { get; set; }

        /// <summary>Saga state store provider name.</summary>
        public string SagaStoreProviderName { get; set; }

        /// <summary>Offset seeker provider name.</summary>
        public string OffsetSeekerProviderName { get; set; }

        /// <summary>Schema registry store provider name.</summary>
        public string SchemaRegistryProviderName { get; set; }

        /// <summary>Distributed lock provider name.</summary>
        public string DistributedLockProviderName { get; set; }

        /// <summary>DLQ reprocessor provider name.</summary>
        public string DlqReprocessorProviderName { get; set; }

        /// <summary>Consumer lag monitor provider name.</summary>
        public string ConsumerLagMonitorProviderName { get; set; }

        /// <summary>Tenant stream registry provider name.</summary>
        public string TenantRegistryProviderName { get; set; }

        /// <summary>Snapshot store provider name.</summary>
        public string SnapshotStoreProviderName { get; set; }

        // ── Tiered storage ────────────────────────────────────────────────────

        /// <summary>
        /// Tiered storage configuration (hot → warm → cold → archive).
        /// When non-null and <see cref="TieredStorageOptions.Enabled"/> is <c>true</c>,
        /// the runtime factory wraps the hot storage provider with a <c>TieredReadRouter</c>.
        /// </summary>
        public TieredStorageOptions TieredStorage { get; set; }
    }

    /// <summary>
    /// Options controlling tiered storage migration from hot to warm, cold, and archive tiers.
    /// Previously these were flat properties on <see cref="BeepStreamingOptions"/>; they are now
    /// grouped for cohesion (R3-P1-02 G2).
    /// </summary>
    public sealed class TieredStorageOptions
    {
        /// <summary>Enable tiered storage.</summary>
        public bool Enabled { get; set; }

        /// <summary>Object store provider name for warm/cold/archive tiers. Default: <c>filesystem</c>.</summary>
        public string ObjectStoreProviderName { get; set; }

        /// <summary>Base path or bucket for tier object storage.</summary>
        public string ObjectStoreBasePath { get; set; }

        /// <summary>Age threshold (ms) before segments move from hot → warm. Default: 1 hour.</summary>
        public long? WarmAgeThresholdMs { get; set; }

        /// <summary>Age threshold (ms) before segments move from warm → cold. Default: 24 hours.</summary>
        public long? ColdAgeThresholdMs { get; set; }

        /// <summary>Object store provider name for cold tier (overrides <see cref="ObjectStoreProviderName"/>).</summary>
        public string ColdProviderName { get; set; }

        /// <summary>Bucket/path for cold tier storage.</summary>
        public string ColdBucket { get; set; }

        /// <summary>Age threshold (ms) before segments move from cold → archive.</summary>
        public long? ArchiveAgeThresholdMs { get; set; }

        /// <summary>Object store provider name for archive tier.</summary>
        public string ArchiveProviderName { get; set; }

        /// <summary>Bucket/path for archive tier storage.</summary>
        public string ArchiveBucket { get; set; }

        /// <summary>Compress segment data when migrating to lower tiers. Default: true.</summary>
        public bool CompressOnMigrate { get; set; } = true;

        /// <summary>Verify checksum after tier migration. Default: true.</summary>
        public bool VerifyAfterMigration { get; set; } = true;

        /// <summary>Max concurrent segment migrations per cycle.</summary>
        public int? MaxConcurrentMigrations { get; set; }

        /// <summary>Interval between tier migration cycles (ms). Default: 900000 (15 min).</summary>
        public long? MigrationIntervalMs { get; set; }
    }
}
