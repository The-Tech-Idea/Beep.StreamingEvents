using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// <see cref="IBeepStreamProviderFactory"/> implementation for the SQLite provider.
    /// Auto-registered via <see cref="SqliteModuleInit"/> when the assembly is loaded.
    /// </summary>
    public sealed class SqliteProviderFactory : IBeepStreamProviderFactory
    {
        public IStreamStorageProvider       CreateStorageProvider(BeepStreamConfigFile c)        => new SQLiteStorageProvider(c);
        public ICheckpointStore             CreateCheckpointStore(BeepStreamConfigFile c)        => new SQLiteCheckpointStore(c);
        public IIdempotencyStore            CreateIdempotencyStore(BeepStreamConfigFile c)       => new SQLiteIdempotencyStore(c);
        public IDeadLetterWriter            CreateDeadLetterWriter(BeepStreamConfigFile c)       => new SQLiteDeadLetterWriter(c);
        public IOutboxStore                 CreateOutboxStore(BeepStreamConfigFile c)            => new SQLiteOutboxStore(c);
        public IDlqReprocessor              CreateDlqReprocessor(BeepStreamConfigFile c)         => new SQLiteDlqReprocessor(c);
        public ILeaderElection              CreateLeaderElection(BeepStreamConfigFile c)         => new SQLiteLeaderElection(c);
        public IEventStore                  CreateEventStore(BeepStreamConfigFile c)             => new SQLiteEventStore(c);
        public IPayloadStore                CreatePayloadStore(BeepStreamConfigFile c)           => new SQLitePayloadStore(c);
        public ISagaStateStore<object>      CreateSagaStateStore(BeepStreamConfigFile c)         => new SQLiteSagaStateStore<object>(c);
        public IOffsetSeeker                CreateOffsetSeeker(BeepStreamConfigFile c)           => new SQLiteOffsetSeeker(c);
        public ISchemaRegistry              CreateSchemaRegistry(BeepStreamConfigFile c)         => new SQLiteSchemaRegistry(c);
        public IDistributedLock             CreateDistributedLock(BeepStreamConfigFile c)        => new SQLiteDistributedLock(c);
        public IConsumerLagMonitor?         CreateConsumerLagMonitor(BeepStreamConfigFile c)     => new SQLiteConsumerLagMonitor(c);
        public ITenantStreamRegistry        CreateTenantStreamRegistry(BeepStreamConfigFile c)   => new SQLiteTenantStreamRegistry(c);
        public ISnapshotStore<object>       CreateSnapshotStore(BeepStreamConfigFile c)          => new SQLiteSnapshotStore<object>(c);
    }
}
