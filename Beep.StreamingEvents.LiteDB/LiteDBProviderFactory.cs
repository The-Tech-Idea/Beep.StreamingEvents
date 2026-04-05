using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// <see cref="IBeepStreamProviderFactory"/> implementation for the LiteDB provider.
    /// Auto-registered via <see cref="LiteDBModuleInit"/> when the assembly is loaded.
    /// </summary>
    public sealed class LiteDBProviderFactory : IBeepStreamProviderFactory
    {
        public IStreamStorageProvider       CreateStorageProvider(BeepStreamConfigFile c)        => new LiteDBStorageProvider(c);
        public ICheckpointStore             CreateCheckpointStore(BeepStreamConfigFile c)        => new LiteDBCheckpointStore(c);
        public IIdempotencyStore            CreateIdempotencyStore(BeepStreamConfigFile c)       => new LiteDBIdempotencyStore(c);
        public IDeadLetterWriter            CreateDeadLetterWriter(BeepStreamConfigFile c)       => new LiteDBDeadLetterWriter(c);
        public IOutboxStore                 CreateOutboxStore(BeepStreamConfigFile c)            => new LiteDBOutboxStore(c);
        public IDlqReprocessor              CreateDlqReprocessor(BeepStreamConfigFile c)         => new LiteDBDlqReprocessor(c);
        public ILeaderElection              CreateLeaderElection(BeepStreamConfigFile c)         => new LiteDBLeaderElection(c);
        public IEventStore                  CreateEventStore(BeepStreamConfigFile c)             => new LiteDBEventStore(c);
        public IPayloadStore                CreatePayloadStore(BeepStreamConfigFile c)           => new LiteDBPayloadStore(c);
        public ISagaStateStore<object>      CreateSagaStateStore(BeepStreamConfigFile c)         => new LiteDBSagaStateStore<object>(c);
        public IOffsetSeeker                CreateOffsetSeeker(BeepStreamConfigFile c)           => new LiteDBOffsetSeeker(c);
        public ISchemaRegistry              CreateSchemaRegistry(BeepStreamConfigFile c)         => new LiteDBSchemaRegistry(c);
        public IDistributedLock             CreateDistributedLock(BeepStreamConfigFile c)        => new LiteDBDistributedLock(c);
        public IConsumerLagMonitor?         CreateConsumerLagMonitor(BeepStreamConfigFile c)     => new LiteDBConsumerLagMonitor(c);
        public ITenantStreamRegistry        CreateTenantStreamRegistry(BeepStreamConfigFile c)   => new LiteDBTenantStreamRegistry(c);
        public ISnapshotStore<object>       CreateSnapshotStore(BeepStreamConfigFile c)          => new LiteDBSnapshotStore<object>(c);
    }
}
