using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// <see cref="IBeepStreamProviderFactory"/> implementation for the PostgreSQL provider.
    /// Auto-registered via <see cref="PostgreSqlModuleInit"/> when the assembly is loaded.
    /// </summary>
    public sealed class PostgreSqlProviderFactory : IBeepStreamProviderFactory
    {
        public IStreamStorageProvider       CreateStorageProvider(BeepStreamConfigFile c)        => new NpgsqlStorageProvider(c);
        public ICheckpointStore             CreateCheckpointStore(BeepStreamConfigFile c)        => new NpgsqlCheckpointStore(c);
        public IIdempotencyStore            CreateIdempotencyStore(BeepStreamConfigFile c)       => new NpgsqlIdempotencyStore(c);
        public IDeadLetterWriter            CreateDeadLetterWriter(BeepStreamConfigFile c)       => new NpgsqlDeadLetterWriter(c);
        public IOutboxStore                 CreateOutboxStore(BeepStreamConfigFile c)            => new NpgsqlOutboxStore(c);
        public IDlqReprocessor              CreateDlqReprocessor(BeepStreamConfigFile c)         => new NpgsqlDlqReprocessor(c);
        public ILeaderElection              CreateLeaderElection(BeepStreamConfigFile c)         => new NpgsqlLeaderElection(c);
        public IEventStore                  CreateEventStore(BeepStreamConfigFile c)             => new NpgsqlEventStore(c);
        public IPayloadStore                CreatePayloadStore(BeepStreamConfigFile c)           => new NpgsqlPayloadStore(c);
        public ISagaStateStore<object>      CreateSagaStateStore(BeepStreamConfigFile c)         => new NpgsqlSagaStateStore<object>(c);
        public IOffsetSeeker                CreateOffsetSeeker(BeepStreamConfigFile c)           => new NpgsqlOffsetSeeker(c);
        public ISchemaRegistry              CreateSchemaRegistry(BeepStreamConfigFile c)         => new NpgsqlSchemaRegistry(c);
        public IDistributedLock             CreateDistributedLock(BeepStreamConfigFile c)        => new NpgsqlDistributedLock(c);
        public IConsumerLagMonitor?         CreateConsumerLagMonitor(BeepStreamConfigFile c)     => new NpgsqlConsumerLagMonitor(c);
        public ITenantStreamRegistry        CreateTenantStreamRegistry(BeepStreamConfigFile c)   => new NpgsqlTenantStreamRegistry(c);
        public ISnapshotStore<object>       CreateSnapshotStore(BeepStreamConfigFile c)          => new NpgsqlSnapshotStore<object>(c);
    }
}
