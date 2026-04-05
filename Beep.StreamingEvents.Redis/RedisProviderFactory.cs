using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// <see cref="IBeepStreamProviderFactory"/> implementation for the Redis provider.
    /// Auto-registered via <see cref="RedisModuleInit"/> when the assembly is loaded.
    /// </summary>
    public sealed class RedisProviderFactory : IBeepStreamProviderFactory
    {
        public IStreamStorageProvider       CreateStorageProvider(BeepStreamConfigFile c)        => new RedisStorageProvider(c);
        public ICheckpointStore             CreateCheckpointStore(BeepStreamConfigFile c)        => new RedisCheckpointStore(c);
        public IIdempotencyStore            CreateIdempotencyStore(BeepStreamConfigFile c)       => new RedisIdempotencyStore(c);
        public IDeadLetterWriter            CreateDeadLetterWriter(BeepStreamConfigFile c)       => new RedisDeadLetterWriter(c);
        public IOutboxStore                 CreateOutboxStore(BeepStreamConfigFile c)            => new RedisOutboxStore(c);
        public IDlqReprocessor              CreateDlqReprocessor(BeepStreamConfigFile c)         => new RedisDlqReprocessor(c);
        public ILeaderElection              CreateLeaderElection(BeepStreamConfigFile c)         => new RedisLeaderElection(c);
        public IEventStore                  CreateEventStore(BeepStreamConfigFile c)             => new RedisEventStore(c);
        public IPayloadStore                CreatePayloadStore(BeepStreamConfigFile c)           => new RedisPayloadStore(c);
        public ISagaStateStore<object>      CreateSagaStateStore(BeepStreamConfigFile c)         => new RedisSagaStateStore<object>(c);
        public IOffsetSeeker                CreateOffsetSeeker(BeepStreamConfigFile c)           => new RedisOffsetSeeker(c);
        public ISchemaRegistry              CreateSchemaRegistry(BeepStreamConfigFile c)         => new RedisSchemaRegistry(c);
        public IDistributedLock             CreateDistributedLock(BeepStreamConfigFile c)        => new RedisDistributedLock(c);
        public IConsumerLagMonitor?         CreateConsumerLagMonitor(BeepStreamConfigFile c)     => new RedisConsumerLagMonitor(c);
        public ITenantStreamRegistry        CreateTenantStreamRegistry(BeepStreamConfigFile c)   => new RedisTenantStreamRegistry(c);
        public ISnapshotStore<object>       CreateSnapshotStore(BeepStreamConfigFile c)          => new RedisSnapshotStore<object>(c);
    }
}
