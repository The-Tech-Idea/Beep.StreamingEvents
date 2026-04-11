using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Dlq;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Health;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Metrics;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Outbox;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Saga;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Init;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Script;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Tenant;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Connector;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Geo;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Kv;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.ObjectStore;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.RateLimit;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Quota;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Schedule;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Query;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Function;
using TheTechIdea.Beep.StreamandEvents.Console.Commands.Encryption;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Headless one-shot command dispatcher.
/// Invoked when there are arguments and the first arg is not "daemon".
/// Delegates to Spectre.Console.Cli — later phases register their commands here.
/// </summary>
public static class CommandDispatch
{
    public static async Task<int> RunAsync(string[] args)
    {
        PlatformHost.Build(args);

        var app = new CommandApp();
        app.Configure(config =>
        {
            config.SetApplicationName("beep-stream");
            config.SetApplicationVersion(
                typeof(CommandDispatch).Assembly.GetName().Version?.ToString() ?? "0.0.1");

            // ── Phase 1: node ─────────────────────────────────────────────────
            config.AddBranch("node", node =>
            {
                node.SetDescription("Node lifecycle commands");
                node.AddCommand<NodeStartCommand>("start")
                    .WithDescription("Start the node");
                node.AddCommand<NodeStopCommand>("stop")
                    .WithDescription("Stop the node gracefully");
                node.AddCommand<NodeStatusCommand>("status")
                    .WithDescription("Show node status");
                node.AddBranch("config", cfg =>
                {
                    cfg.SetDescription("Node configuration commands");
                    cfg.AddCommand<NodeConfigShowCommand>("show")
                        .WithDescription("Print resolved configuration");
                    cfg.AddCommand<NodeConfigSetCommand>("set")
                        .WithDescription("Patch one configuration key");
                });
                node.AddCommand<NodeResetCommand>("reset")
                    .WithDescription("Wipe local storage and re-initialise");
                node.AddCommand<NodeExportCommand>("export")
                    .WithDescription("Export config to JSON (stdout or file)");
                node.AddCommand<NodeConnectCommand>("connect")
                    .WithDescription("Probe and register a remote node by URL");
                node.AddCommand<NodeRemoteListCommand>("remote-list")
                    .WithDescription("List all remote nodes registered in the local registry");
            });

            // ── Phase 2: topic ────────────────────────────────────────────────
            config.AddBranch("topic", topic =>
            {
                topic.SetDescription("Topic management commands");
                topic.AddCommand<TopicCreateCommand>("create")
                    .WithDescription("Create a new topic");
                topic.AddCommand<TopicListCommand>("list")
                    .WithDescription("List all topics");
                topic.AddCommand<TopicDescribeCommand>("describe")
                    .WithDescription("Show detailed topic information");
                topic.AddCommand<TopicDeleteCommand>("delete")
                    .WithDescription("Delete a topic");
                topic.AddCommand<TopicAlterCommand>("alter")
                    .WithDescription("Alter topic configuration");
                topic.AddCommand<TopicPurgeCommand>("purge")
                    .WithDescription("Purge all messages from a topic");
                topic.AddCommand<TopicOffsetsCommand>("offsets")
                    .WithDescription("Show partition offsets and consumer group lag");
                topic.AddCommand<TopicImportCommand>("import")
                    .WithDescription("Import topics from a YAML/JSON definition file");
                topic.AddCommand<TopicExportCommand>("export")
                    .WithDescription("Export topics to a YAML/JSON definition file");
            });

            // ── Phase 3: produce / consume ────────────────────────────────────
            config.AddCommand<ProduceCommand>("produce")
                .WithDescription("Produce messages to a topic");
            config.AddCommand<ConsumeCommand>("consume")
                .WithDescription("Consume messages from a topic (live tail)");

            // ── Phase 4: cluster ──────────────────────────────────────────────
            config.AddBranch("cluster", cluster =>
            {
                cluster.SetDescription("Cluster management commands");

                cluster.AddCommand<ClusterInitCommand>("init")
                    .WithDescription("Bootstrap the first controller node");
                cluster.AddCommand<ClusterJoinCommand>("join")
                    .WithDescription("Join an existing cluster via seed addresses");
                cluster.AddCommand<ClusterStatusCommand>("status")
                    .WithDescription("Show high-level cluster summary");

                cluster.AddBranch("nodes", nodes =>
                {
                    nodes.SetDescription("Cluster node management");
                    nodes.AddCommand<ClusterNodesListCommand>("list")
                        .WithDescription("List all nodes in the cluster");
                    nodes.AddCommand<ClusterNodesAddCommand>("add")
                        .WithDescription("Register a new broker node");
                    nodes.AddCommand<ClusterNodesRemoveCommand>("remove")
                        .WithDescription("Decommission (drain + remove) a node");
                    nodes.AddCommand<ClusterNodesRestartCommand>("restart")
                        .WithDescription("Gracefully restart a live node with a new incarnation");
                    nodes.AddCommand<ClusterNodeAddChildCommand>("add-child")
                        .WithDescription("Ask a remote leader to register an orphan node");
                });

                cluster.AddCommand<ClusterLeaderCommand>("leader")
                    .WithDescription("Show current controller leader and epoch");
                cluster.AddCommand<ClusterRebalanceCommand>("rebalance")
                    .WithDescription("Trigger partition rebalance and show before/after diff");
                cluster.AddCommand<ClusterFailoverCommand>("failover")
                    .WithDescription("Force failover for a specific node's partitions");
                cluster.AddCommand<ClusterTopologyCommand>("topology")
                    .WithDescription("Render ASCII topology tree for the cluster");
            });

            // ── Phase 5: consumer groups ──────────────────────────────────────
            config.AddBranch("cg", cg =>
            {
                cg.SetDescription("Consumer group management commands");
                cg.AddCommand<CgListCommand>("list")
                    .WithDescription("List all consumer groups with state and lag");
                cg.AddCommand<CgDescribeCommand>("describe")
                    .WithDescription("Members and per-partition lag for a group");
                cg.AddCommand<CgDeleteCommand>("delete")
                    .WithDescription("Remove a group and all its committed offsets");
                cg.AddCommand<CgResetCommand>("reset")
                    .WithDescription("Bulk-reset offsets for a group and topic");
                cg.AddCommand<CgSeekCommand>("seek")
                    .WithDescription("Seek a single partition to an explicit offset");
                cg.AddCommand<CgLagCommand>("lag")
                    .WithDescription("Single-shot lag snapshot (table | json | csv)");
                cg.AddCommand<CgWatchCommand>("watch")
                    .WithDescription("Live refreshing lag dashboard (Ctrl-C to stop)");
                cg.AddCommand<CgMembersCommand>("members")
                    .WithDescription("List active members of a consumer group");
            });

            // ── Phase 6: dead letter queue ────────────────────────────────────
            config.AddBranch("dlq", dlq =>
            {
                dlq.SetDescription("Dead Letter Queue management commands");
                dlq.AddCommand<DlqListCommand>("list")
                    .WithDescription("List all .dlq topics with depth and last-failure time");
                dlq.AddCommand<DlqInspectCommand>("inspect")
                    .WithDescription("Browse DLQ messages paginated (interactive or batch)");
                dlq.AddCommand<DlqReplayCommand>("replay")
                    .WithDescription("Replay DLQ messages back to original or alternate topic");
                dlq.AddCommand<DlqPurgeCommand>("purge")
                    .WithDescription("Purge all messages from a DLQ topic");
                dlq.AddCommand<DlqWatchCommand>("watch")
                    .WithDescription("Live-tail new DLQ arrivals (Ctrl-C to stop)");
                dlq.AddCommand<DlqStatsCommand>("stats")
                    .WithDescription("Show failure-reason breakdown for a DLQ topic");
            });

            config.AddBranch("schema", schema =>
            {
                schema.SetDescription("Schema registry management commands");
                schema.AddCommand<SchemaListCommand>("list")
                    .WithDescription("List all registered schema subjects");
                schema.AddCommand<SchemaGetCommand>("get")
                    .WithDescription("Show the definition of a schema subject (latest or specific version)");
                schema.AddCommand<SchemaRegisterCommand>("register")
                    .WithDescription("Register a new schema definition from a file");
                schema.AddCommand<SchemaValidateCommand>("validate")
                    .WithDescription("Validate a JSON payload against a registered schema");
                schema.AddCommand<SchemaCompatCommand>("compat")
                    .WithDescription("Check compatibility of a candidate schema against existing versions");
                schema.AddCommand<SchemaVersionsCommand>("versions")
                    .WithDescription("List all versions of a schema subject");
                schema.AddCommand<SchemaDeleteCommand>("delete")
                    .WithDescription("Delete a specific version or all versions of a schema subject");
                schema.AddCommand<SchemaExportCommand>("export")
                    .WithDescription("Export registered schemas to a ZIP archive");
                schema.AddCommand<SchemaImportCommand>("import")
                    .WithDescription("Import schemas from a ZIP archive");
            });

            // ── Phase 8: saga ──────────────────────────────────────────────────
            config.AddBranch("saga", saga =>
            {
                saga.SetDescription("Saga orchestration management commands");
                saga.AddCommand<SagaListCommand>("list")
                    .WithDescription("List sagas with optional status/type filter");
                saga.AddCommand<SagaDescribeCommand>("describe")
                    .WithDescription("Show full details and step history for a saga");
                saga.AddCommand<SagaCancelCommand>("cancel")
                    .WithDescription("Cancel a running saga (sets Compensating state)");
                saga.AddCommand<SagaRetryCommand>("retry")
                    .WithDescription("Retry a failed or timed-out saga");
                saga.AddCommand<SagaWatchCommand>("watch")
                    .WithDescription("Live-poll sagas for state changes (Ctrl-C to stop)");
                saga.AddCommand<SagaStatsCommand>("stats")
                    .WithDescription("Show saga counts by status and type");
            });

            // ── Phase 8: outbox ────────────────────────────────────────────────
            config.AddBranch("outbox", outbox =>
            {
                outbox.SetDescription("Transactional outbox management commands");
                outbox.AddCommand<OutboxPendingCommand>("pending")
                    .WithDescription("List pending outbox records not yet dispatched");
                outbox.AddCommand<OutboxDispatchCommand>("dispatch")
                    .WithDescription("Force-dispatch pending outbox records (dev/test tool)");
                outbox.AddCommand<OutboxAbandonCommand>("abandon")
                    .WithDescription("Abandon a specific outbox record by ID");
                outbox.AddCommand<OutboxStatsCommand>("stats")
                    .WithDescription("Show outbox statistics: counts, attempt distribution, oldest entry");
            });

            // ── Phase 9: tenant ───────────────────────────────────────────────────────
            config.AddBranch("tenant", tenant =>
            {
                tenant.SetDescription("Multi-tenant lifecycle management commands");
                tenant.AddCommand<TenantListCommand>("list")
                    .WithDescription("List all tenants (active, suspended, retired)");
                tenant.AddCommand<TenantDescribeCommand>("describe")
                    .WithDescription("Show detailed tenant metadata and quota policy");
                tenant.AddCommand<TenantRegisterCommand>("register")
                    .WithDescription("Onboard a new tenant");
                tenant.AddCommand<TenantSuspendCommand>("suspend")
                    .WithDescription("Suspend a tenant, blocking produce/consume");
                tenant.AddCommand<TenantActivateCommand>("activate")
                    .WithDescription("Re-activate a suspended tenant");
                tenant.AddCommand<TenantRetireCommand>("retire")
                    .WithDescription("Permanently decommission a tenant (irreversible)");
                tenant.AddCommand<TenantStreamsCommand>("streams")
                    .WithDescription("Show stream namespace and quota for a tenant");
                tenant.AddCommand<TenantEventsCommand>("events")
                    .WithDescription("Show lifecycle event log; --tail to stream live");
            });

            // ── Phase 11: storage management ─────────────────────────────────────
            config.AddBranch("storage", storage =>
            {
                storage.SetDescription("Storage backend management commands");
                storage.AddCommand<StorageStatusCommand>("status")
                    .WithDescription("Show current storage provider, connection info and ping latency");
                storage.AddCommand<StorageSwitchCommand>("switch")
                    .WithDescription("Switch active storage provider (writes config; --hot migrates live data)");
                storage.AddCommand<StorageMigrateCommand>("migrate")
                    .WithDescription("Copy topics and messages from the active provider to another backend");
                storage.AddCommand<StorageVerifyCommand>("verify")
                    .WithDescription("Verify storage backend connectivity with a round-trip health check");
                storage.AddCommand<StorageInitCommand>("init")
                    .WithDescription("Initialise (or re-initialise) storage schema idempotently");
                storage.AddCommand<StorageBackupCommand>("backup")
                    .WithDescription("Export all topics and messages to a gzip NDJSON archive");
                storage.AddCommand<StorageRestoreCommand>("restore")
                    .WithDescription("Import topics and messages from a gzip NDJSON archive");
                storage.AddCommand<StorageListProvidersCommand>("list-providers")
                    .WithDescription("List all supported storage backend providers and their capabilities");
            });

            // ── Phase 10: health & metrics ────────────────────────────────────────
            config.AddCommand<HealthCommand>("health")
                .WithDescription("Show node and component health status (--watch for live, --format json)");

            config.AddCommand<CapabilitiesCommand>("capabilities")
                .WithDescription("Show runtime-discoverable admin capability status by feature area");

            config.AddBranch("metrics", metrics =>
            {
                metrics.SetDescription("Stream engine metrics commands");
                metrics.AddCommand<MetricsCommand>("show")
                    .WithDescription("Display engine metrics snapshot (--watch, --format table|prometheus|json)");
                metrics.AddCommand<MetricsServeCommand>("serve")
                    .WithDescription("Start HTTP metrics server (/metrics /health) — default port 9090");
            });

            // ── Phase 12: script runner ────────────────────────────────────────────
            config.AddCommand<RunScriptCommand>("run")
                .WithDescription("Execute a .beep script file line by line");

            // ── Phase 13: bootstrap wizard ─────────────────────────────────────────
            config.AddCommand<InitCommand>("init")
                .WithDescription("Interactive setup wizard — configure a new Beep node");

            // ── R3 Phase 16: connectors ───────────────────────────────────────────
            config.AddBranch("connector", connector =>
            {
                connector.SetDescription("Managed connector lifecycle commands");
                connector.AddCommand<ConnectorListCommand>("list")
                    .WithDescription("List all connectors");
                connector.AddCommand<ConnectorStatusCommand>("status")
                    .WithDescription("Show detailed connector status");
                connector.AddCommand<ConnectorCreateCommand>("create")
                    .WithDescription("Create a new connector");
                connector.AddCommand<ConnectorDeleteCommand>("delete")
                    .WithDescription("Delete a connector");
                connector.AddCommand<ConnectorPauseCommand>("pause")
                    .WithDescription("Pause a running connector");
                connector.AddCommand<ConnectorResumeCommand>("resume")
                    .WithDescription("Resume a paused connector");
                connector.AddCommand<ConnectorRestartCommand>("restart")
                    .WithDescription("Restart a connector");
                connector.AddCommand<ConnectorTypesCommand>("types")
                    .WithDescription("List available connector types");
                connector.AddCommand<ConnectorHealthCommand>("health")
                    .WithDescription("Show connector health overview");
            });

            // ── R3 Phase 17: geo-replication ──────────────────────────────────────
            config.AddBranch("geo", geo =>
            {
                geo.SetDescription("Geo-replication and multi-cluster commands");
                geo.AddBranch("cluster", cluster =>
                {
                    cluster.SetDescription("Remote cluster management");
                    cluster.AddCommand<GeoClusterListCommand>("list")
                        .WithDescription("List registered remote clusters");
                    cluster.AddCommand<GeoClusterRegisterCommand>("register")
                        .WithDescription("Register a remote cluster");
                    cluster.AddCommand<GeoClusterRemoveCommand>("remove")
                        .WithDescription("Remove a remote cluster");
                });
                geo.AddBranch("policy", policy =>
                {
                    policy.SetDescription("Replication policy management");
                    policy.AddCommand<GeoPolicyListCommand>("list")
                        .WithDescription("List replication policies");
                    policy.AddCommand<GeoPolicyCreateCommand>("create")
                        .WithDescription("Create a replication policy");
                    policy.AddCommand<GeoPolicyDeleteCommand>("delete")
                        .WithDescription("Delete a replication policy");
                    policy.AddCommand<GeoPolicyStatusCommand>("status")
                        .WithDescription("Show replication policy status");
                });
                geo.AddCommand<GeoPauseCommand>("pause")
                    .WithDescription("Pause replication for a policy");
                geo.AddCommand<GeoResumeCommand>("resume")
                    .WithDescription("Resume replication for a policy");
                geo.AddCommand<GeoFailoverCommand>("failover")
                    .WithDescription("Trigger failover to a target cluster");
            });

            // ── R3 Phase 18: KV / Object store ───────────────────────────────────
            config.AddBranch("kv", kv =>
            {
                kv.SetDescription("Key-Value store bucket and key commands");
                kv.AddBranch("bucket", bucket =>
                {
                    bucket.SetDescription("KV bucket management");
                    bucket.AddCommand<KvBucketListCommand>("list")
                        .WithDescription("List KV buckets");
                    bucket.AddCommand<KvBucketCreateCommand>("create")
                        .WithDescription("Create a KV bucket");
                    bucket.AddCommand<KvBucketDeleteCommand>("delete")
                        .WithDescription("Delete a KV bucket");
                    bucket.AddCommand<KvBucketStatusCommand>("status")
                        .WithDescription("Show KV bucket detail");
                });
                kv.AddCommand<KvGetCommand>("get")
                    .WithDescription("Get a key value");
                kv.AddCommand<KvPutCommand>("put")
                    .WithDescription("Put a key value");
                kv.AddCommand<KvKeysCommand>("keys")
                    .WithDescription("List keys in a bucket");
            });

            config.AddBranch("object", obj =>
            {
                obj.SetDescription("Object store bucket commands");
                obj.AddBranch("bucket", bucket =>
                {
                    bucket.SetDescription("Object bucket management");
                    bucket.AddCommand<ObjectBucketListCommand>("list")
                        .WithDescription("List object buckets");
                    bucket.AddCommand<ObjectBucketCreateCommand>("create")
                        .WithDescription("Create an object bucket");
                    bucket.AddCommand<ObjectBucketDeleteCommand>("delete")
                        .WithDescription("Delete an object bucket");
                    bucket.AddCommand<ObjectBucketStatusCommand>("status")
                        .WithDescription("Show object bucket detail");
                });
            });

            // ── R3 Phase 19: rate limits / quotas / scheduling ────────────────────
            config.AddBranch("ratelimit", rl =>
            {
                rl.SetDescription("Client rate limiting commands");
                rl.AddCommand<RateLimitGetCommand>("get")
                    .WithDescription("Get rate limit for a client");
                rl.AddCommand<RateLimitSetCommand>("set")
                    .WithDescription("Set rate limit for a client");
                rl.AddCommand<RateLimitRemoveCommand>("remove")
                    .WithDescription("Remove rate limit for a client");
            });

            config.AddBranch("quota", quota =>
            {
                quota.SetDescription("Tenant quota management commands");
                quota.AddCommand<QuotaGetCommand>("get")
                    .WithDescription("Get tenant quota");
                quota.AddCommand<QuotaSetCommand>("set")
                    .WithDescription("Set tenant quota");
                quota.AddCommand<QuotaUsageCommand>("usage")
                    .WithDescription("Show tenant usage vs quota");
            });

            config.AddBranch("schedule", sched =>
            {
                sched.SetDescription("Scheduled message commands");
                sched.AddCommand<ScheduleListCommand>("list")
                    .WithDescription("List scheduled messages for a topic");
                sched.AddCommand<ScheduleCancelCommand>("cancel")
                    .WithDescription("Cancel a scheduled message");
            });

            // ── R3 Phase 20: query / BeepQL ───────────────────────────────────────
            config.AddBranch("query", query =>
            {
                query.SetDescription("BeepQL stream query commands");
                query.AddCommand<QueryExecCommand>("exec")
                    .WithDescription("Execute a BeepQL query");
                query.AddCommand<QueryExplainCommand>("explain")
                    .WithDescription("Show execution plan for a BeepQL query");
                query.AddCommand<QueryReplCommand>("repl")
                    .WithDescription("Interactive BeepQL REPL");
                query.AddBranch("continuous", cq =>
                {
                    cq.SetDescription("Continuous query management");
                    cq.AddCommand<QueryContinuousListCommand>("list")
                        .WithDescription("List continuous queries");
                    cq.AddCommand<QueryContinuousDropCommand>("drop")
                        .WithDescription("Drop a continuous query");
                });
            });

            // ── R3 Phase 21: functions ────────────────────────────────────────────
            config.AddBranch("function", fn =>
            {
                fn.SetDescription("Stream processing function commands");
                fn.AddCommand<FunctionListCommand>("list")
                    .WithDescription("List deployed functions");
                fn.AddCommand<FunctionStatusCommand>("status")
                    .WithDescription("Show function detail and metrics");
                fn.AddCommand<FunctionDeployCommand>("deploy")
                    .WithDescription("Deploy a new function");
                fn.AddCommand<FunctionStartCommand>("start")
                    .WithDescription("Start a function");
                fn.AddCommand<FunctionStopCommand>("stop")
                    .WithDescription("Stop a function");
                fn.AddCommand<FunctionPauseCommand>("pause")
                    .WithDescription("Pause a function");
                fn.AddCommand<FunctionResumeCommand>("resume")
                    .WithDescription("Resume a paused function");
                fn.AddCommand<FunctionDeleteCommand>("delete")
                    .WithDescription("Delete a function");
            });

            // ── R3 Phase 22: encryption ───────────────────────────────────────────
            config.AddBranch("encryption", enc =>
            {
                enc.SetDescription("Encryption key and topic encryption commands");
                enc.AddBranch("key", key =>
                {
                    key.SetDescription("Encryption key management");
                    key.AddCommand<EncryptionKeyListCommand>("list")
                        .WithDescription("List encryption keys");
                    key.AddCommand<EncryptionKeyGenerateCommand>("generate")
                        .WithDescription("Generate a new encryption key");
                    key.AddCommand<EncryptionKeyRotateCommand>("rotate")
                        .WithDescription("Rotate an encryption key");
                    key.AddCommand<EncryptionKeyDeleteCommand>("delete")
                        .WithDescription("Delete an encryption key");
                });
                enc.AddBranch("topic", topic =>
                {
                    topic.SetDescription("Topic encryption configuration");
                    topic.AddCommand<EncryptionTopicGetCommand>("get")
                        .WithDescription("Get topic encryption config");
                    topic.AddCommand<EncryptionTopicSetCommand>("set")
                        .WithDescription("Set topic encryption config");
                });
            });

            config.PropagateExceptions();
        });

        try
        {
            return await app.RunAsync(args);
        }
        catch (Exception ex)
        {
            AnsiConsole.WriteException(ex, ExceptionFormats.ShortenEverything);
            return 1;
        }
    }
}
