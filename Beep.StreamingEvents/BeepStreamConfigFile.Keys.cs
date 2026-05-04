using System.Collections.Frozen;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class BeepStreamConfigFile
    {
        internal sealed record ConfigKeyDef(
            string Canonical,
            string[] HostAliases,
            bool IsJsonFriendly,
            bool IsNodeRecordStructured);

        /// <summary>
        /// Single authoritative list of all canonical configuration keys.
        /// <para>
        /// <see cref="JsonFriendlyKeys"/> and <see cref="NodeRecordStructuredKeys"/> are computed
        /// from this array. <see cref="BeepStreamHostConfiguration.KnownBindings"/> is also
        /// generated from this array, ensuring a single edit point for every new key.
        /// </para>
        /// </summary>
        internal static readonly ConfigKeyDef[] AllKeys =
        [
            // ── Node identity ─────────────────────────────────────────────────────
            new("node.id",
                ["nodeId", "node:id", "node.id"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("node.endpoint",
                ["endpoint", "node:endpoint", "node.endpoint"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("node.display.name",
                ["displayName", "node:displayName", "display.name"],
                IsJsonFriendly: true, IsNodeRecordStructured: false),

            new("node.role",
                ["role", "node:role", "node.role"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("node.metrics.port",
                ["metricsPort", "metrics:port", "node.metrics.port"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            // ── Storage ───────────────────────────────────────────────────────────
            new("storage.provider",
                ["storageProvider", "storage:provider", "storage.provider"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("storage.file.data.dir",
                ["storage:file:dataDir", "storage:file:data:dir", "storage.file.data.dir"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("storage.file.segment.max.bytes",
                ["storage:file:segmentMaxBytes", "storage:file:segmentSizeBytes", "storage:file:segment:max:bytes", "storage.file.segment.max.bytes"],
                IsJsonFriendly: true, IsNodeRecordStructured: false),

            new("storage.file.index.interval",
                ["storage:file:indexInterval", "storage:file:indexIntervalBytes", "storage:file:index:interval", "storage.file.index.interval"],
                IsJsonFriendly: true, IsNodeRecordStructured: false),

            new("storage.sqlite.connection.string",
                ["storage:sqlite:connectionString", "storage.sqlite.connection.string"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("storage.litedb.connection.string",
                ["storage:litedb:connectionString", "storage.litedb.connection.string"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("storage.postgres.connection.string",
                ["storage:postgres:connectionString", "storage.postgres.connection.string"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("storage.sqlserver.connection.string",
                ["storage:sqlserver:connectionString", "storage.sqlserver.connection.string"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("storage.redis.connection.string",
                ["storage:redis:connectionString", "storage.redis.connection.string"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            // ── Per-concern provider keys ─────────────────────────────────────────
            new("checkpoint.provider",
                ["checkpointProvider", "checkpoint:provider", "checkpoint.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("idempotency.provider",
                ["idempotencyProvider", "idempotency:provider", "idempotency.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("dlq.provider",
                ["deadLetterProvider", "dlq:provider", "dlq.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("outbox.provider",
                ["outboxProvider", "outbox:provider", "outbox.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("leader.election.provider",
                ["leaderElectionProvider", "leader:election:provider", "leader.election.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("event.store.provider",
                ["eventStoreProvider", "event:store:provider", "event.store.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("payload.store.provider",
                ["payloadStoreProvider", "payload:store:provider", "payload.store.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("saga.store.provider",
                ["sagaStoreProvider", "saga:store:provider", "saga.store.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("offset.seeker.provider",
                ["offsetSeekerProvider", "offset:seeker:provider", "offset.seeker.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("schema.registry.provider",
                ["schemaRegistryProvider", "schema:registry:provider", "schema.registry.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("lock.provider",
                ["distributedLockProvider", "lock:provider", "lock.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("dlq.reprocessor.provider",
                ["dlqReprocessorProvider", "dlq:reprocessor:provider", "dlq.reprocessor.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("lag.monitor.provider",
                ["consumerLagMonitorProvider", "lag:monitor:provider", "lag.monitor.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tenant.registry.provider",
                ["tenantRegistryProvider", "tenant:registry:provider", "tenant.registry.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("snapshot.store.provider",
                ["snapshotStoreProvider", "snapshot:store:provider", "snapshot.store.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            // ── Cluster ───────────────────────────────────────────────────────────
            new("cluster.id",
                ["clusterId", "cluster:id", "cluster.id"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("cluster.enabled",
                ["clusterEnabled", "cluster:enabled", "cluster.enabled"],
                IsJsonFriendly: true, IsNodeRecordStructured: false),

            new("cluster.seeds",
                ["clusterSeeds", "cluster:seeds", "cluster.seeds"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("cluster.replication.factor",
                ["replicationFactor", "cluster:replicationFactor", "cluster.replication.factor"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            // ── HTTP / metrics ────────────────────────────────────────────────────
            new("http.enabled",
                ["httpEnabled", "http:enabled", "http.enabled"],
                IsJsonFriendly: true, IsNodeRecordStructured: false),

            new("http.port",
                ["httpPort", "http:port", "http.port"],
                IsJsonFriendly: true, IsNodeRecordStructured: true),

            new("http.health.enabled",
                ["healthEnabled", "http:health:enabled", "http.health.enabled"],
                IsJsonFriendly: true, IsNodeRecordStructured: false),

            // ── Tiered storage ────────────────────────────────────────────────────
            new("tier.enabled",
                ["tieredStorageEnabled", "tier:enabled", "tier.enabled"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.object.store.provider",
                ["tierObjectStoreProvider", "tier:objectStoreProvider", "tier:object:store:provider", "tier.object.store.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.object.store.base.path",
                ["tierObjectStoreBasePath", "tier:objectStoreBasePath", "tier:object:store:base:path", "tier.object.store.base.path"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.warm.age.ms",
                ["tierWarmAgeThresholdMs", "tier:warm:age:ms", "tier.warm.age.ms"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.cold.age.ms",
                ["tierColdAgeThresholdMs", "tier:cold:age:ms", "tier.cold.age.ms"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.cold.provider",
                ["tierColdProviderName", "tier:cold:provider", "tier.cold.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.cold.bucket",
                ["tierColdBucket", "tier:cold:bucket", "tier.cold.bucket"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.archive.age.ms",
                ["tierArchiveAgeThresholdMs", "tier:archive:age:ms", "tier.archive.age.ms"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.archive.provider",
                ["tierArchiveProviderName", "tier:archive:provider", "tier.archive.provider"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.archive.bucket",
                ["tierArchiveBucket", "tier:archive:bucket", "tier.archive.bucket"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.compress.on.migrate",
                ["tierCompressOnMigrate", "tier:compress:on:migrate", "tier.compress.on.migrate"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.verify.after.migration",
                ["tierVerifyAfterMigration", "tier:verify:after:migration", "tier.verify.after.migration"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.max.concurrent.migrations",
                ["tierMaxConcurrentMigrations", "tier:max:concurrent:migrations", "tier.max.concurrent.migrations"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),

            new("tier.migration.interval.ms",
                ["tierMigrationIntervalMs", "tier:migration:interval:ms", "tier.migration.interval.ms"],
                IsJsonFriendly: false, IsNodeRecordStructured: false),
        ];

        private static readonly FrozenSet<string> _jsonFriendlyKeys =
            AllKeys.Where(k => k.IsJsonFriendly)
                   .Select(k => k.Canonical)
                   .ToFrozenSet(System.StringComparer.OrdinalIgnoreCase);

        private static readonly FrozenSet<string> _nodeRecordStructuredKeys =
            AllKeys.Where(k => k.IsNodeRecordStructured)
                   .Select(k => k.Canonical)
                   .ToFrozenSet(System.StringComparer.OrdinalIgnoreCase);
    }
}
