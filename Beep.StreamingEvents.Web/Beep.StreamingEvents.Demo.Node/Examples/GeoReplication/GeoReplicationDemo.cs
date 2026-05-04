using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;
using TheTechIdea.Beep.StreamandEvents.GeoReplication;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.GeoReplication;

internal sealed class GeoReplicationDemo : DemoNodeBase
{
    private const string SourceClusterId = "cluster-a";
    private const string TargetClusterId = "cluster-b";
    private const string PolicyName = "orders-us-to-eu";
    private const string TopicName = "orders-geo-demo";

    private string? _isolatedConfigFile;

    protected override string DefaultConfigFile => _isolatedConfigFile ??= CreateIsolatedConfigFile();
    protected override string BannerTitle => "   Beep Streaming - Geo Replication Demo    ";
    protected override bool ShowIdleNotice => false;

    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var paths = ResolveGeoPaths(context.Options.Configuration, context.Options.StorageDataDir);

        Directory.CreateDirectory(paths.ClusterADataDir);
        Directory.CreateDirectory(paths.ClusterBDataDir);

        await using var sourceStorage = new FileBasedStorageProvider(paths.ClusterADataDir);
        await using var targetStorage = new FileBasedStorageProvider(paths.ClusterBDataDir);
        var sourceBroker = new StorageBackedBrokerAdapter(sourceStorage);
        var targetBroker = new StorageBackedBrokerAdapter(targetStorage);
        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Warning));

        await sourceBroker.ConnectAsync(cancellationToken).ConfigureAwait(false);
        await targetBroker.ConnectAsync(cancellationToken).ConfigureAwait(false);

        var topic = new TopicDescriptor { TopicName = TopicName, PartitionCount = 1 };
        await sourceBroker.EnsureTopicAsync(topic, cancellationToken).ConfigureAwait(false);
        await targetBroker.EnsureTopicAsync(topic, cancellationToken).ConfigureAwait(false);

        await using var registry = new ClusterRegistry(SourceClusterId, loggerFactory.CreateLogger<ClusterRegistry>());
        registry.Register(new ClusterEndpoint
        {
            ClusterId = SourceClusterId,
            Endpoint = "https://cluster-a.beep.local:9092",
            Region = "us-east",
            Role = ClusterRole.Primary,
            AuthToken = "demo-token-a"
        });
        registry.Register(new ClusterEndpoint
        {
            ClusterId = TargetClusterId,
            Endpoint = "https://cluster-b.beep.local:9092",
            Region = "eu-west",
            Role = ClusterRole.Mirror,
            AuthToken = "demo-token-b"
        });
        registry.PingDelegate = static (endpoint, ct) => Task.FromResult(TimeSpan.FromMilliseconds(endpoint.ClusterId == TargetClusterId ? 18 : 5));
        await registry.RunHeartbeatAsync(cancellationToken).ConfigureAwait(false);

        var monitor = new ReplicationMonitor();
        await using var geoManager = new GeoReplicationManager(
            registry,
            monitor,
            loggerFactory.CreateLogger<GeoReplicationManager>(),
            SourceClusterId,
            clusterId => clusterId switch
            {
                SourceClusterId => sourceBroker,
                TargetClusterId => targetBroker,
                _ => null
            })
        {
            OffsetStore = new InMemoryReplicationOffsetStore(),
            MaxReplicationHops = 5
        };

        geoManager.AddPolicy(new ReplicationPolicyConfig
        {
            PolicyName = PolicyName,
            SourceClusterId = SourceClusterId,
            TargetClusterId = TargetClusterId,
            Mode = ReplicationMode.ActivePassive,
            Topics = { TopicName },
            ConflictStrategy = ConflictResolution.OriginClusterWins,
            SyncInterval = TimeSpan.FromMilliseconds(150),
            MaxBatchSize = 2,
            IsActive = true
        });
        geoManager.StartPolicy(PolicyName);

        Console.WriteLine($"[{nodeId}] Geo-replication demo: publish on {SourceClusterId}, mirror to {TargetClusterId}, then consume the replicated events from the target cluster.");
        Console.WriteLine($"[{nodeId}] remote cluster health -> {registry.GetHealth(TargetClusterId)?.State}");

        using var consumeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        consumeCts.CancelAfter(TimeSpan.FromSeconds(15));
        var consumeTask = ConsumeMessagesAsync(targetBroker, expectedCount: 2, consumeCts.Token);

        var outboundEvents = new[]
        {
            CreatePublishRequest("ORD-GEO-001", "CUST-GEO-001", 129.95m),
            CreatePublishRequest("ORD-GEO-002", "CUST-GEO-002", 64.50m)
        };

        foreach (var publishRequest in outboundEvents)
        {
            var result = await sourceBroker.PublishAsync(publishRequest, cancellationToken).ConfigureAwait(false);
            if (!result.Success)
            {
                Console.Error.WriteLine($"[{nodeId}] Failed to publish source event {publishRequest.EventId}: {result.FailureReason ?? "unknown publish error"}");
                return 1;
            }

            Console.WriteLine($"[{nodeId}] source publish -> {publishRequest.EventId}");
        }

        var replicatedMessages = await consumeTask.ConfigureAwait(false);
        var snapshotReady = await WaitForReplicationSnapshotAsync(monitor, outboundEvents.Length, cancellationToken).ConfigureAwait(false);
        var targetMessages = await targetStorage.ReadAsync(TopicName, 0, 0, 10, cancellationToken).ConfigureAwait(false);
        var snapshot = monitor.GetSnapshot(PolicyName);

        Console.WriteLine(
            $"[{nodeId}] replicated={snapshot?.MessagesReplicated ?? 0}, errors={snapshot?.Errors ?? 0}, skipped={snapshot?.Skipped ?? 0}, lagMs={snapshot?.ReplicationLagMs ?? 0}");
        Console.WriteLine($"[{nodeId}] target cluster stored messages -> {targetMessages.Count}");

        if (!snapshotReady || replicatedMessages.Count != outboundEvents.Length || targetMessages.Count != outboundEvents.Length)
        {
            Console.Error.WriteLine($"[{nodeId}] Replication did not reach the expected target message count.");
            return 1;
        }

        foreach (var message in replicatedMessages)
        {
            var payload = Encoding.UTF8.GetString(message.PayloadBytes);
            var originCluster = message.Headers?.TryGetValue(StreamHeaderNames.OriginCluster, out var origin) == true ? origin : "(missing)";
            var replicationPolicy = message.Headers?.TryGetValue(StreamHeaderNames.ReplicationPolicy, out var policy) == true ? policy : "(missing)";
            Console.WriteLine($"[{nodeId}] target consume -> {message.EventId} origin={originCluster} policy={replicationPolicy} payload={payload}");
        }

        var missingHeaders = targetMessages.Any(message =>
            message.Headers is null
            || !message.Headers.ContainsKey(StreamHeaderNames.OriginCluster)
            || !message.Headers.ContainsKey(StreamHeaderNames.ReplicationPolicy)
            || !message.Headers.ContainsKey(StreamHeaderNames.ReplicationHop));

        if (missingHeaders)
        {
            Console.Error.WriteLine($"[{nodeId}] Replicated messages reached the target cluster but the geo-replication headers were incomplete.");
            return 1;
        }

        Console.WriteLine($"[{nodeId}] Geo-replication demo complete. Messages published on {SourceClusterId} were mirrored into {TargetClusterId} and consumed there through the existing geo-replication manager.");
        return 0;
    }

    private static async Task<List<BrokerMessage>> ConsumeMessagesAsync(
        StorageBackedBrokerAdapter broker,
        int expectedCount,
        CancellationToken cancellationToken)
    {
        var messages = new List<BrokerMessage>(expectedCount);
        var request = new BrokerSubscribeRequest
        {
            Topic = TopicName,
            ConsumerGroupId = "geo-demo-target-consumer",
            AutoCommit = true
        };

        await foreach (var message in broker.SubscribeAsync(request, cancellationToken).ConfigureAwait(false))
        {
            messages.Add(message);
            if (messages.Count >= expectedCount)
                break;
        }

        return messages;
    }

    private static async Task<bool> WaitForReplicationSnapshotAsync(
        ReplicationMonitor monitor,
        int expectedCount,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            while (true)
            {
                timeoutCts.Token.ThrowIfCancellationRequested();

                var snapshot = monitor.GetSnapshot(PolicyName);
                if (snapshot is not null && snapshot.MessagesReplicated >= expectedCount)
                    return true;

                await Task.Delay(TimeSpan.FromMilliseconds(100), timeoutCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static BrokerPublishRequest CreatePublishRequest(string orderId, string customerId, decimal totalAmount)
    {
        var payload = JsonSerializer.Serialize(new
        {
            orderId,
            customerId,
            totalAmount
        });

        return new BrokerPublishRequest
        {
            Topic = TopicName,
            EventId = $"evt-{orderId.ToLowerInvariant()}",
            IdempotencyKey = $"idemp-{orderId.ToLowerInvariant()}",
            PartitionKey = orderId,
            PayloadBytes = Encoding.UTF8.GetBytes(payload),
            ContentType = "application/json",
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [StreamHeaderNames.EventType] = "OrderPlaced",
                ["occurred-at"] = DateTimeOffset.UtcNow.ToString("O")
            }
        };
    }

    private static GeoPaths ResolveGeoPaths(IConfiguration configuration, string storageDataDir)
    {
        var storageRoot = string.Equals(storageDataDir, "(default)", StringComparison.Ordinal)
            ? Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "geo-replication-default")
            : storageDataDir;

        var clusterADataDir = configuration["demo:geoReplication:clusterADataDir"]
            ?? Path.Combine(storageRoot, "geo-replication", "cluster-a");
        var clusterBDataDir = configuration["demo:geoReplication:clusterBDataDir"]
            ?? Path.Combine(storageRoot, "geo-replication", "cluster-b");

        return new GeoPaths(clusterADataDir, clusterBDataDir);
    }

    private static string CreateIsolatedConfigFile()
    {
        var templatePath = ResolveTemplateConfigPath();
        var root = JsonNode.Parse(File.ReadAllText(templatePath))?.AsObject()
            ?? throw new InvalidOperationException($"Unable to load demo config template '{templatePath}'.");

        var runId = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        var storageDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "geo-replication", runId);
        var clusterADataDir = Path.Combine(storageDir, "cluster-a");
        var clusterBDataDir = Path.Combine(storageDir, "cluster-b");
        var nodeDataDir = Path.Combine(storageDir, "node");
        var tempConfigDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "configs");
        Directory.CreateDirectory(tempConfigDir);

        var storage = root["storage"] as JsonObject ?? new JsonObject();
        root["storage"] = storage;

        var file = storage["file"] as JsonObject ?? new JsonObject();
        storage["file"] = file;
        file["dataDir"] = nodeDataDir;

        var demo = root["demo"] as JsonObject ?? new JsonObject();
        root["demo"] = demo;

        var geoReplication = demo["geoReplication"] as JsonObject ?? new JsonObject();
        demo["geoReplication"] = geoReplication;
        geoReplication["clusterADataDir"] = clusterADataDir;
        geoReplication["clusterBDataDir"] = clusterBDataDir;

        var configPath = Path.Combine(tempConfigDir, $"geo-replication-{runId}.json");
        File.WriteAllText(configPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return configPath;
    }

    private static string ResolveTemplateConfigPath()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "config", "geo-replication.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Beep.StreamingEvents.Web", "Beep.StreamingEvents.Demo.Node", "config", "geo-replication.json"),
            Path.Combine(AppContext.BaseDirectory, "config", "geo-replication.json")
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(
            "Unable to locate the geo-replication demo config template.",
            string.Join(Environment.NewLine, candidates));
    }

    private sealed record GeoPaths(string ClusterADataDir, string ClusterBDataDir);
}
