using System;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Creates all store/provider instances for a named storage backend.
    /// Implement this interface in a provider package (e.g. Beep.StreamingEvents.Sqlite)
    /// and register it with <see cref="BeepStreaming.RegisterProviderFactory"/> —
    /// or let the package's <c>[ModuleInitializer]</c> auto-register on assembly load.
    /// </summary>
    public interface IBeepStreamProviderFactory
    {
        /// <summary>Creates the message storage provider (broker adapter backend).</summary>
        IStreamStorageProvider CreateStorageProvider(BeepStreamConfigFile config);

        /// <summary>
        /// Creates the application-level consumer checkpoint store.
        /// <para>
        /// This store tracks application stream-processing positions with <c>string</c> partition keys.
        /// It is distinct from <see cref="IConsumerOffsetStore"/>, which tracks broker group protocol
        /// offsets with <c>int</c> partition indices. See <c>Docs/ConsumerPositionContracts.md</c>.
        /// </para>
        /// </summary>
        ICheckpointStore CreateCheckpointStore(BeepStreamConfigFile config);

        /// <summary>Creates the idempotency store.</summary>
        IIdempotencyStore CreateIdempotencyStore(BeepStreamConfigFile config);

        /// <summary>Creates the dead-letter writer.</summary>
        IDeadLetterWriter CreateDeadLetterWriter(BeepStreamConfigFile config);

        /// <summary>Creates the outbox store.</summary>
        IOutboxStore CreateOutboxStore(BeepStreamConfigFile config);

        /// <summary>Creates the DLQ reprocessor.</summary>
        IDlqReprocessor CreateDlqReprocessor(BeepStreamConfigFile config);

        /// <summary>Creates the leader election implementation.</summary>
        ILeaderElection CreateLeaderElection(BeepStreamConfigFile config);

        /// <summary>Creates the append-only event store.</summary>
        IEventStore CreateEventStore(BeepStreamConfigFile config);

        /// <summary>Creates the raw-payload store.</summary>
        IPayloadStore CreatePayloadStore(BeepStreamConfigFile config);

        /// <summary>Creates the saga state store (open generic instantiated as <c>object</c>).</summary>
        ISagaStateStore<object> CreateSagaStateStore(BeepStreamConfigFile config);

        /// <summary>Creates the partition offset seeker.</summary>
        IOffsetSeeker CreateOffsetSeeker(BeepStreamConfigFile config);

        /// <summary>Creates the per-provider schema registry store.</summary>
        ISchemaRegistry CreateSchemaRegistry(BeepStreamConfigFile config);

        /// <summary>Creates the distributed lock.</summary>
        IDistributedLock CreateDistributedLock(BeepStreamConfigFile config);

        /// <summary>
        /// Creates the consumer lag monitor.
        /// Return <c>null</c> if this provider does not support lag monitoring.
        /// </summary>
        IConsumerLagMonitor? CreateConsumerLagMonitor(BeepStreamConfigFile config);

        /// <summary>Creates the tenant stream registry.</summary>
        ITenantStreamRegistry CreateTenantStreamRegistry(BeepStreamConfigFile config);

        /// <summary>Creates the snapshot store (open generic instantiated as <c>object</c>).</summary>
        ISnapshotStore<object> CreateSnapshotStore(BeepStreamConfigFile config);
    }
}
