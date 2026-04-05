using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// <see cref="IBeepStreamProviderFactory"/> implementation for the SQL Server provider.
    /// Auto-registered via <see cref="SqlServerModuleInit"/> when the assembly is loaded.
    /// </summary>
    public sealed class SqlServerProviderFactory : IBeepStreamProviderFactory
    {
        public IStreamStorageProvider       CreateStorageProvider(BeepStreamConfigFile c)        => new SqlServerStorageProvider(c);
        public ICheckpointStore             CreateCheckpointStore(BeepStreamConfigFile c)        => new SqlServerCheckpointStore(c);
        public IIdempotencyStore            CreateIdempotencyStore(BeepStreamConfigFile c)       => new SqlServerIdempotencyStore(c);
        public IDeadLetterWriter            CreateDeadLetterWriter(BeepStreamConfigFile c)       => new SqlServerDeadLetterWriter(c);
        public IOutboxStore                 CreateOutboxStore(BeepStreamConfigFile c)            => new SqlServerOutboxStore(c);
        public IDlqReprocessor              CreateDlqReprocessor(BeepStreamConfigFile c)         => new SqlServerDlqReprocessor(c);
        public ILeaderElection              CreateLeaderElection(BeepStreamConfigFile c)         => new SqlServerLeaderElection(c);
        public IEventStore                  CreateEventStore(BeepStreamConfigFile c)             => new SqlServerEventStore(c);
        public IPayloadStore                CreatePayloadStore(BeepStreamConfigFile c)           => new SqlServerPayloadStore(c);
        public ISagaStateStore<object>      CreateSagaStateStore(BeepStreamConfigFile c)         => new SqlServerSagaStateStore<object>(c);
        public IOffsetSeeker                CreateOffsetSeeker(BeepStreamConfigFile c)           => new SqlServerOffsetSeeker(c);
        public ISchemaRegistry              CreateSchemaRegistry(BeepStreamConfigFile c)         => new SqlServerSchemaRegistry(c);
        public IDistributedLock             CreateDistributedLock(BeepStreamConfigFile c)        => new SqlServerDistributedLock(c);
        public IConsumerLagMonitor?         CreateConsumerLagMonitor(BeepStreamConfigFile c)     => new SqlServerConsumerLagMonitor(c);
        public ITenantStreamRegistry        CreateTenantStreamRegistry(BeepStreamConfigFile c)   => new SqlServerTenantStreamRegistry(c);
        public ISnapshotStore<object>       CreateSnapshotStore(BeepStreamConfigFile c)          => new SqlServerSnapshotStore<object>(c);
    }
}
