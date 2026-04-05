namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Built-in provider factory for the File-based storage backend.
    /// Registered automatically via <see cref="BeepStreaming"/> static constructor.
    /// </summary>
    internal sealed class FileProviderFactory : IBeepStreamProviderFactory
    {
        public IStreamStorageProvider    CreateStorageProvider(BeepStreamConfigFile c)  => new FileBasedStorageProvider(c);
        public ICheckpointStore          CreateCheckpointStore(BeepStreamConfigFile c)  => new FileCheckpointStore(c);
        public IIdempotencyStore         CreateIdempotencyStore(BeepStreamConfigFile c) => new FileIdempotencyStore(c);
        public IDeadLetterWriter         CreateDeadLetterWriter(BeepStreamConfigFile c) => new FileDeadLetterWriter(c);
        public IOutboxStore              CreateOutboxStore(BeepStreamConfigFile c)       => new FileOutboxStore(c);
        public IDlqReprocessor           CreateDlqReprocessor(BeepStreamConfigFile c)   => new FileDlqReprocessor(c);
        public ILeaderElection           CreateLeaderElection(BeepStreamConfigFile c)   => new FileLeaderElection(c);
        public IEventStore               CreateEventStore(BeepStreamConfigFile c)       => new FileEventStore(c);
        public IPayloadStore             CreatePayloadStore(BeepStreamConfigFile c)     => new FilePayloadStore(c);
        public ISagaStateStore<object>   CreateSagaStateStore(BeepStreamConfigFile c)   => new FileSagaStateStore<object>(c);
        public IOffsetSeeker             CreateOffsetSeeker(BeepStreamConfigFile c)     => new FileOffsetSeeker(c);
        public ISchemaRegistry           CreateSchemaRegistry(BeepStreamConfigFile c)   => new FileSchemaRegistry(c);
        public IDistributedLock          CreateDistributedLock(BeepStreamConfigFile c)  => new FileDistributedLock(c);
        public ITenantStreamRegistry     CreateTenantStreamRegistry(BeepStreamConfigFile c) => new FileTenantStreamRegistry(c);
        public ISnapshotStore<object>    CreateSnapshotStore(BeepStreamConfigFile c)    => new FileSnapshotStore<object>(c);

        /// <summary>File provider does not support consumer lag monitoring. Returns null.</summary>
        public IConsumerLagMonitor? CreateConsumerLagMonitor(BeepStreamConfigFile c) => null;
    }
}
