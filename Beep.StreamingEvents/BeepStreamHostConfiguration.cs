using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Builds a <see cref="BeepStreamConfigFile"/> from host-specific configuration sources.
/// Hosts supply a simple key lookup delegate so the shared runtime bootstrap can stay
/// independent from any particular configuration framework.
/// </summary>
public static class BeepStreamHostConfiguration
{
    public static BeepStreamConfigFile Create(Func<string, string?> getValue, string defaultStorageProvider = "memory")
    {
        ArgumentNullException.ThrowIfNull(getValue);

        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Set(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                props[key] = value;
        }

        string? First(params string[] keys)
        {
            foreach (var key in keys)
            {
                var value = getValue(key);
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return null;
        }

        Set("node.id", First("nodeId", "node:id", "node.id"));
        Set("node.role", First("role", "node:role", "node.role"));

        Set("storage.provider", First("storageProvider", "storage:provider", "storage.provider") ?? defaultStorageProvider);
        Set("storage.file.data.dir", First("storage:file:dataDir", "storage:file:data:dir", "storage.file.data.dir"));
        Set("storage.sqlite.connection.string", First("storage:sqlite:connectionString", "storage.sqlite.connection.string"));
        Set("storage.litedb.connection.string", First("storage:litedb:connectionString", "storage.litedb.connection.string"));
        Set("storage.postgres.connection.string", First("storage:postgres:connectionString", "storage.postgres.connection.string"));
        Set("storage.sqlserver.connection.string", First("storage:sqlserver:connectionString", "storage.sqlserver.connection.string"));
        Set("storage.redis.connection.string", First("storage:redis:connectionString", "storage.redis.connection.string"));

        Set("checkpoint.provider", First("checkpointProvider", "checkpoint:provider", "checkpoint.provider"));
        Set("idempotency.provider", First("idempotencyProvider", "idempotency:provider", "idempotency.provider"));
        Set("dlq.provider", First("deadLetterProvider", "dlq:provider", "dlq.provider"));
        Set("outbox.provider", First("outboxProvider", "outbox:provider", "outbox.provider"));
        Set("leader.election.provider", First("leaderElectionProvider", "leader:election:provider", "leader.election.provider"));
        Set("event.store.provider", First("eventStoreProvider", "event:store:provider", "event.store.provider"));
        Set("payload.store.provider", First("payloadStoreProvider", "payload:store:provider", "payload.store.provider"));
        Set("saga.store.provider", First("sagaStoreProvider", "saga:store:provider", "saga.store.provider"));
        Set("offset.seeker.provider", First("offsetSeekerProvider", "offset:seeker:provider", "offset.seeker.provider"));
        Set("schema.registry.provider", First("schemaRegistryProvider", "schema:registry:provider", "schema.registry.provider"));
        Set("lock.provider", First("distributedLockProvider", "lock:provider", "lock.provider"));
        Set("dlq.reprocessor.provider", First("dlqReprocessorProvider", "dlq:reprocessor:provider", "dlq.reprocessor.provider"));
        Set("lag.monitor.provider", First("consumerLagMonitorProvider", "lag:monitor:provider", "lag.monitor.provider"));
        Set("tenant.registry.provider", First("tenantRegistryProvider", "tenant:registry:provider", "tenant.registry.provider"));
        Set("snapshot.store.provider", First("snapshotStoreProvider", "snapshot:store:provider", "snapshot.store.provider"));

        Set("tier.enabled", First("tieredStorageEnabled", "tier:enabled", "tier.enabled"));
        Set("tier.object.store.provider", First(
            "tierObjectStoreProvider",
            "tier:objectStoreProvider",
            "tier:object:store:provider",
            "tier.object.store.provider"));
        Set("tier.object.store.base.path", First(
            "tierObjectStoreBasePath",
            "tier:objectStoreBasePath",
            "tier:object:store:base:path",
            "tier.object.store.base.path"));
        Set("tier.warm.age.ms", First("tierWarmAgeThresholdMs", "tier:warm:age:ms", "tier.warm.age.ms"));
        Set("tier.cold.age.ms", First("tierColdAgeThresholdMs", "tier:cold:age:ms", "tier.cold.age.ms"));
        Set("tier.cold.provider", First("tierColdProviderName", "tier:cold:provider", "tier.cold.provider"));
        Set("tier.cold.bucket", First("tierColdBucket", "tier:cold:bucket", "tier.cold.bucket"));
        Set("tier.archive.age.ms", First("tierArchiveAgeThresholdMs", "tier:archive:age:ms", "tier.archive.age.ms"));
        Set("tier.archive.provider", First("tierArchiveProviderName", "tier:archive:provider", "tier.archive.provider"));
        Set("tier.archive.bucket", First("tierArchiveBucket", "tier:archive:bucket", "tier.archive.bucket"));
        Set("tier.compress.on.migrate", First("tierCompressOnMigrate", "tier:compress:on:migrate", "tier.compress.on.migrate"));
        Set("tier.verify.after.migration", First("tierVerifyAfterMigration", "tier:verify:after:migration", "tier.verify.after.migration"));
        Set("tier.max.concurrent.migrations", First("tierMaxConcurrentMigrations", "tier:max:concurrent:migrations", "tier.max.concurrent.migrations"));
        Set("tier.migration.interval.ms", First("tierMigrationIntervalMs", "tier:migration:interval:ms", "tier.migration.interval.ms"));

        return new BeepStreamConfigFile(props);
    }
}