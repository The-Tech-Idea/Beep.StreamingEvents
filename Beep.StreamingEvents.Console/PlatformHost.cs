using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Admin.Storage;
using TheTechIdea.Beep.StreamandEvents.Admin.Tenants;
using TheTechIdea.Beep.StreamandEvents.Console.Services;
using TheTechIdea.Beep.StreamandEvents.Health;
using TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Builds the <see cref="IHost"/> DI container used by both daemon mode and headless commands.
/// Config hierarchy (last wins): beep-node.json → ~/.beep/beep-node.json → /etc/beep/beep-node.json
///   → BEEP_* environment variables → command-line args
/// </summary>
public static class PlatformHost
{
    private static IHost? _host;

    // Captured after BuildNode so we can register IStreamStorageProvider separately.
    private static IStreamStorageProvider? _capturedStorageProvider;

    // Captured runtime services created alongside the node.
    private static IBrokerAdapter? _capturedBrokerAdapter;
    private static IEventSerializer? _capturedSerializer;
    private static IPayloadStore? _capturedPayloadStore;
    private static ITierMigrationService? _capturedTierMigrationService;
    private static IConsumerLagMonitor? _capturedConsumerLagMonitor;

    // Captured cluster instance for optional cluster-command usage.
    private static IBeepStreamCluster? _capturedCluster;

    /// <summary>Resolved service provider for use by command classes.</summary>
    public static IServiceProvider Services => (_host ?? throw new InvalidOperationException(
        "PlatformHost.Build() must be called before accessing Services.")).Services;

    /// <summary>
    /// Builds (but does not start) the host.  Call once at process startup.
    /// </summary>
    public static IHost Build(string[] args)
    {
        if (_host != null) return _host;   // idempotent — REPL calls this on every dispatch

        _host = Host.CreateDefaultBuilder(args)
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                // Add console logging only in daemon mode; commands control their own output.
                logging.AddConsole();
                logging.SetMinimumLevel(LogLevel.Warning);
            })
            .ConfigureAppConfiguration((_, cfg) =>
            {
                foreach (var path in BeepStreamConfigFile.GetDefaultNodeConfigSearchPaths())
                    cfg.AddJsonFile(path, optional: true, reloadOnChange: false);

                // 4. BEEP_* environment variables (: separator for nested keys)
                cfg.AddEnvironmentVariables("BEEP_");

                // 5. CLI overrides
                cfg.AddCommandLine(args);
            })
            .ConfigureServices((ctx, services) =>
            {
                var cfg = ctx.Configuration;
                var tieredStorageEnabled = BuildStreamConfig(cfg).ToStreamingOptions().TieredStorage is { Enabled: true };

                // Resolve the BeepStreamConfigFile from IConfiguration
                services.AddSingleton(sp => BuildStreamConfig(cfg));

                // Register the node as a singleton — created lazily on first resolve
                services.AddSingleton(sp =>
                {
                    var streamCfg = sp.GetRequiredService<BeepStreamConfigFile>();
                    return BuildNode(cfg, streamCfg);
                });

                // Register IStreamStorageProvider; depends on the node singleton being built first.
                services.AddSingleton<IStreamStorageProvider>(sp =>
                {
                    _ = sp.GetRequiredService<IBeepStreamNode>(); // ensure BuildNode ran & provider captured
                    return _capturedStorageProvider ?? new InMemoryStorageProvider();
                });

                services.AddSingleton<IBrokerAdapter>(sp =>
                {
                    _ = sp.GetRequiredService<IBeepStreamNode>();
                    return _capturedBrokerAdapter
                        ?? throw new InvalidOperationException("The broker adapter was not initialized by BuildNode.");
                });

                services.AddSingleton<IEventSerializer>(sp =>
                {
                    _ = sp.GetRequiredService<IBeepStreamNode>();
                    return _capturedSerializer ?? new JsonEventSerializer();
                });

                services.AddSingleton<IPayloadStore>(sp =>
                {
                    _ = sp.GetRequiredService<IBeepStreamNode>();
                    return _capturedPayloadStore ?? new InMemoryPayloadStore();
                });

                if (tieredStorageEnabled)
                {
                    services.AddSingleton<ITierMigrationService>(sp =>
                    {
                        _ = sp.GetRequiredService<IBeepStreamNode>();
                        return _capturedTierMigrationService
                            ?? throw new InvalidOperationException("Tiered storage is enabled but the migration service was not initialized.");
                    });
                }

                // Register IBeepStreamCluster — optional; only used by cluster commands.
                // Builds a cluster from the resolved stream configuration.
                services.AddSingleton<IBeepStreamCluster>(sp =>
                {
                    _ = sp.GetRequiredService<IBeepStreamNode>(); // ensure BuildNode ran
                    var streamCfg = sp.GetRequiredService<BeepStreamConfigFile>();
                    _capturedCluster = BeepStreaming.CreateCluster(streamCfg.ToClusterConfig());
                    return _capturedCluster;
                });

                services.AddSingleton<IStreamWatchdog>(sp =>
                {
                    var cluster = sp.GetRequiredService<IBeepStreamCluster>() as BeepStreamingCluster;
                    return cluster?.Watchdog ?? NoopStreamWatchdog.Instance;
                });

                // Register DLQ services — in-memory implementations for dev/test.
                // Production deployments swap these for SQLite/PostgreSQL/etc. variants.
                services.AddSingleton<IDlqReprocessor, InMemoryDlqReprocessor>();
                services.AddSingleton<IDeadLetterWriter>(sp =>
                    new InMemoryDeadLetterWriter());

                // Unified offset store — durable via IStreamStorageProvider.
                services.AddSingleton<IConsumerOffsetStore, StorageBackedOffsetStore>();

                // Register Schema Registry services.
                services.AddSingleton<ISchemaRegistry, InMemoryStreamSchemaRegistry>();
                services.AddSingleton<ISchemaSubjectCatalog, SchemaSubjectCatalog>();

                // Register Saga and Outbox services — in-memory for dev/test.
                services.AddSingleton<ISagaStateStore<JsonElement>, InMemorySagaStateStore<JsonElement>>();
                services.AddSingleton<ISagaStateStore<object>, InMemorySagaStateStore<object>>();
                services.AddSingleton<IOutboxStore, InMemoryOutboxStore>();

                // Register Tenant services — in-memory for dev/test.
                services.AddSingleton<ITenantStreamRegistry, InMemoryTenantRegistry>();
                services.AddSingleton<TenantLifecycleService>();
                services.AddSingleton<ITenantLifecycleFacade, TenantLifecycleFacade>();

                // ── Phase 10: Health contributors ────────────────────────────────────────
                services.AddSingleton<IHealthContributor, StorageHealthContributor>();
                services.AddSingleton<IHealthContributor, StreamEngineHealthContributor>();
                services.AddSingleton<IHealthContributor, ConsumerGroupHealthContributor>();
                services.AddSingleton<IHealthContributor, DlqHealthContributor>();
                services.AddSingleton<IHealthContributor, SystemHealthContributor>();

                // ── Phase 10: Metrics services ───────────────────────────────────────────
                services.AddSingleton<IMetricsCollector, MetricsCollector>();
                services.AddSingleton<PrometheusExporter>();
                services.AddSingleton<HttpMetricsServer>();

                // ── Alert pipeline ────────────────────────────────────────────────────────
                services.AddSingleton<AlertManager>();
                services.AddSingleton<IAlertSink>(sp => sp.GetRequiredService<AlertManager>());
                services.AddSingleton<IAlertAdministrationFacade, AlertAdministrationFacade>();

                // Watchdog → AlertManager bridge.
                services.AddSingleton(sp =>
                {
                    var cluster = sp.GetRequiredService<IBeepStreamCluster>() as BeepStreamingCluster;
                    var watchdog = cluster?.Watchdog
                        ?? throw new InvalidOperationException("Cluster watchdog is not available.");
                    var sink = sp.GetRequiredService<IAlertSink>();
                    return new WatchdogAlertBridge(watchdog, sink);
                });

                // ── Phase 11: Storage management services ─────────────────────────────────
                services.AddSingleton<StorageMigrationService>();
                services.AddSingleton<StorageBackupService>();
                services.AddSingleton<StorageRestoreService>();
                services.AddSingleton<IStorageOperationsFacade, StorageOperationsFacade>();
                services.AddSingleton<INodeRuntimeProfileFacade, NodeRuntimeProfileFacade>();
                services.AddSingleton<RetentionEnforcementService>();
                services.AddSingleton<LagCalculatorService>();
                // ── Phase 12: Remote-node registry and admin client ───────────────────────
                // JsonFileNodeRepository persists both the beep-nodes registry and per-node config files.
                // NodeRegistrySyncService probes every registered node on the configured interval.
                var nodeRepositoryOptions = new NodeRepositoryOptions();
                cfg.GetSection("NodeRepository").Bind(nodeRepositoryOptions);
                services.AddSingleton(Options.Create(nodeRepositoryOptions));
                services.AddSingleton<INodeRepository, JsonFileNodeRepository>();
                services.AddSingleton<INodeRegistry>(sp => sp.GetRequiredService<INodeRepository>());

                // Single shared HttpClient used by RemoteNodeClient, NodeAdminManager,
                // and any other component that needs outbound HTTP.
                // Callers must NOT dispose this instance — it is owned by the DI container.
                services.AddSingleton<HttpClient>(_ => new HttpClient
                {
                    Timeout = TimeSpan.FromSeconds(10)
                });

                // RemoteNodeClient receives the shared HttpClient via constructor injection.
                services.AddSingleton<RemoteNodeClient>();
                services.AddSingleton(sp => new NodeInfoServer(
                    (BeepStreamingNode)sp.GetRequiredService<IBeepStreamNode>(),
                    sp.GetRequiredService<INodeRegistry>(),
                    async (spec, ct) =>
                    {
                        var cluster = sp.GetRequiredService<IBeepStreamCluster>() as BeepStreamingCluster;
                        if (cluster is null)
                        {
                            return new NodeJoinAcceptance
                            {
                                Accepted = false,
                                NodeId = spec.NodeId,
                                ClusterId = spec.ClusterId,
                                Role = spec.Role,
                                Error = "Cluster join handler is unavailable.",
                            };
                        }

                        return await cluster.AcceptOrphanJoinAsync(spec, ct).ConfigureAwait(false);
                    }));
                services.AddHostedService<NodeRegistrySyncService>();

                // ── Phase 18: Admin service + dependencies ────────────────────────────────
                // Extract the EventStreamingCoordinator from the node (created by BuildNode).
                services.AddSingleton(sp =>
                    ((BeepStreamingNode)sp.GetRequiredService<IBeepStreamNode>()).Coordinator);

                services.AddSingleton<IBrokerAdminClient>(sp =>
                    sp.GetRequiredService<EventStreamingCoordinator>().BrokerAdminClient);

                services.AddSingleton<ISubscriptionAdminService>(sp =>
                    sp.GetRequiredService<EventStreamingCoordinator>());

                services.AddSingleton<IStreamRuntimeReadModel>(sp =>
                    sp.GetRequiredService<EventStreamingCoordinator>());

                // Also register as IStreamEndpoint for edge adapters.
                services.AddSingleton<IStreamEndpoint>(sp =>
                    sp.GetRequiredService<EventStreamingCoordinator>());

                services.AddSingleton<IConsumerLagMonitor>(sp =>
                {
                    _ = sp.GetRequiredService<IBeepStreamNode>();
                    return _capturedConsumerLagMonitor ?? NoopConsumerLagMonitor.Instance;
                });

                // Security / audit stores — in-memory for dev/test.
                services.AddSingleton<IAuditLogStore, InMemoryAuditLogStore>();
                services.AddSingleton<IApiKeyStore, InMemoryApiKeyStore>();
                services.AddSingleton<IUserStore, InMemoryUserStore>();
                services.AddSingleton<IAuthConfigStore, InMemoryAuthConfigStore>();
                services.AddSingleton<IStreamingAdminSecurityService, StreamingAdminSecurityService>();
                services.AddSingleton<IStreamingAdminSchemaService, StreamingAdminSchemaService>();
                services.AddSingleton<IStreamingAdminTenantService, StreamingAdminTenantService>();
                services.AddSingleton<IBackupStore, InMemoryBackupStore>();
                services.AddSingleton<IMigrationStore, InMemoryMigrationStore>();
                services.AddSingleton<IStreamingAdminStorageService>(sp =>
                    new StreamingAdminStorageService(
                        sp.GetRequiredService<IStreamStorageProvider>(),
                        sp.GetRequiredService<IBackupStore>(),
                        sp.GetRequiredService<IMigrationStore>(),
                        sp.GetRequiredService<ILogger<StreamingAdminService>>()));
                services.AddSingleton<IStreamingAdminMessageService>(sp =>
                    new StreamingAdminMessageService(
                        sp.GetRequiredService<IStreamStorageProvider>(),
                        sp.GetRequiredService<IDlqReprocessor>(),
                        sp.GetRequiredService<IOutboxStore>(),
                        sp.GetRequiredService<ILogger<StreamingAdminService>>()));
                services.AddSingleton<IStreamingAdminConsumerService>(sp =>
                    new StreamingAdminConsumerService(
                        sp.GetRequiredService<IBrokerAdminClient>(),
                        sp.GetRequiredService<ILogger<StreamingAdminService>>()));

                // The admin service – single orchestration layer over all lower-level services.
                services.AddSingleton<IStreamingAdminService>(sp =>
                {
                    var admin = ActivatorUtilities.CreateInstance<StreamingAdminService>(sp);
                    admin.SetTenantLifecycleService(sp.GetRequiredService<TenantLifecycleService>());
                    admin.SetAlertManager(sp.GetRequiredService<AlertManager>());
                    admin.SetAlertAdministrationFacade(sp.GetRequiredService<IAlertAdministrationFacade>());

                    admin.SetKvObjectStoreServices(
                        sp.GetRequiredService<IBrokerAdapter>(),
                        sp.GetRequiredService<IEventSerializer>(),
                        sp.GetRequiredService<IPayloadStore>());

                    if (sp.GetService<ITierMigrationService>() is { } tierMigrationService)
                        admin.SetTierMigrationService(tierMigrationService);

                    // Wire optional node admin manager.
                    var repository  = sp.GetRequiredService<INodeRepository>();
                    var http        = sp.GetRequiredService<HttpClient>();
                    var nodeAdmin   = new NodeAdminManager(repository, http);
                    admin.SetNodeAdminManager(nodeAdmin);

                    // Phase C: Wire retention, watchdog, and lag calculator.
                    admin.SetRetentionService(sp.GetRequiredService<RetentionEnforcementService>());
                    admin.SetLagCalculator(sp.GetRequiredService<LagCalculatorService>());

                    var cluster = sp.GetRequiredService<IBeepStreamCluster>() as BeepStreamingCluster;
                    if (cluster?.Watchdog is { } watchdog)
                        admin.SetWatchdog(watchdog);

                    if (cluster is not null)
                        admin.SetNodeLifecycleService(new StreamingAdminNodeLifecycleService(cluster));

                    // Note: ReplicationManager is per-node and not publicly exposed by the cluster.
                    // ISR admin methods will return 501 until a public accessor is added.

                    return admin;
                });

                // Daemon background service
                services.AddHostedService<NodeDaemonService>();
            })
            .Build();

        return _host;
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Translates <see cref="IConfiguration"/> (JSON + env vars) into a
    /// <see cref="BeepStreamConfigFile"/> understood by the streaming engine.
    /// </summary>
    private static BeepStreamConfigFile BuildStreamConfig(IConfiguration cfg)
        => BeepStreamHostConfiguration.CreateEffective(
            key => cfg[key],
            BeepStreamConfigFile.GetDefaultNodeConfigSearchPaths(),
            defaultStorageProvider: "memory");

    /// <summary>Builds the <see cref="IBeepStreamNode"/> from config.</summary>
    private static IBeepStreamNode BuildNode(IConfiguration cfg, BeepStreamConfigFile streamCfg)
    {
        var instanceId = streamCfg.GetString("node.id")
            ?? cfg["nodeId"]
            ?? $"node-{Environment.MachineName.ToLowerInvariant()}";

        var runtime = BeepStreamRuntimeFactory.Create(streamCfg, instanceId);
        _capturedStorageProvider = runtime.StorageProvider;
        _capturedBrokerAdapter = runtime.BrokerAdapter;
        _capturedSerializer = runtime.Serializer;
        _capturedPayloadStore = runtime.PayloadStore;
        _capturedTierMigrationService = runtime.TierMigrationService;
        _capturedConsumerLagMonitor = runtime.Services.ConsumerLagMonitor;

        return runtime.Node;
    }

    private sealed class NoopConsumerLagMonitor : IConsumerLagMonitor
    {
        public static NoopConsumerLagMonitor Instance { get; } = new();

        public void RegisterGroup(string topic, string consumerGroup)
        {
        }

        public void UnregisterGroup(string topic, string consumerGroup)
        {
        }

        public Task<ConsumerGroupLagReport> GetLagAsync(
            string topic,
            string consumerGroup,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ConsumerGroupLagReport
            {
                ConsumerGroup = consumerGroup,
                SampledAt = DateTimeOffset.UtcNow,
                Snapshots = []
            });
        }

        public Task<IReadOnlyList<ConsumerGroupLagReport>> GetAllLagsAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<ConsumerGroupLagReport>>([]);
        }

        public async IAsyncEnumerable<ConsumerGroupLagReport> PollAsync(
            TimeSpan interval,
            [EnumeratorCancellation]
            CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class NoopStreamWatchdog : IStreamWatchdog
    {
        public static NoopStreamWatchdog Instance { get; } = new();

        public bool IsRunning { get; private set; }

#pragma warning disable CS0067
        public event EventHandler<NodeHealthChangedEventArgs>? NodeHealthChanged;
        public event EventHandler<WatchdogAlertEventArgs>? AlertRaised;
        public event EventHandler<NodeHealthEventArgs>? NodeBecameSuspect;
        public event EventHandler<NodeHealthEventArgs>? NodeDeclaredDead;
        public event EventHandler<NodeHealthEventArgs>? NodeRecovered;
#pragma warning restore CS0067

        public Task StartAsync(IBeepStreamCluster cluster, CancellationToken cancellationToken = default)
        {
            IsRunning = true;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            IsRunning = true;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            IsRunning = false;
            return Task.CompletedTask;
        }

        public IReadOnlyDictionary<string, NodeHealthSnapshot> GetAllHealth()
        {
            return new Dictionary<string, NodeHealthSnapshot>();
        }

        public ValueTask DisposeAsync()
        {
            IsRunning = false;
            return ValueTask.CompletedTask;
        }
    }
}
