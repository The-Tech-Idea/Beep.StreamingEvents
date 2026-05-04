using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class RuntimeProviderParityRegressionTest
{
    [Fact]
    public async Task CreateFromConfig_WithExplicitMemoryStorage_PreservesExtendedResolvedProviderServices()
    {
        var root = CreateTempDirectory();
        try
        {
            var configPath = Path.Combine(root, "beep.properties");
            var dataPath = Path.Combine(root, "data");
            var config = new BeepStreamConfigFile();
            config.Set("node.id", "mixed-provider-node");
            config.Set("storage.provider", "memory");
            config.Set("storage.file.data.dir", dataPath);
            config.Set("checkpoint.provider", "file");
            config.Set("event.store.provider", "file");
            config.Set("offset.seeker.provider", "file");
            config.Set("schema.registry.provider", "file");
            config.Set("lock.provider", "file");
            config.Set("dlq.reprocessor.provider", "file");
            config.Set("tenant.registry.provider", "file");
            config.Set("snapshot.store.provider", "file");
            config.Set("saga.store.provider", "file");
            await config.SaveAsync(configPath);

            var node = Assert.IsType<BeepStreamingNode>(BeepStreaming.CreateFromConfig(configPath));
            try
            {
                Assert.Equal("InMemory", node.Coordinator.Broker.BrokerType);
                Assert.IsType<FileCheckpointStore>(node.Coordinator.RuntimeServices.CheckpointStore);
                Assert.IsType<FileEventStore>(node.Coordinator.RuntimeServices.EventStore);
                Assert.IsType<FileOffsetSeeker>(node.Coordinator.RuntimeServices.OffsetSeeker);
                Assert.IsType<FileSchemaRegistry>(node.Coordinator.RuntimeServices.SchemaRegistryStore);
                Assert.IsType<FileDistributedLock>(node.Coordinator.RuntimeServices.DistributedLock);
                Assert.IsType<FileDlqReprocessor>(node.Coordinator.RuntimeServices.DlqReprocessor);
                Assert.IsType<FileTenantStreamRegistry>(node.Coordinator.RuntimeServices.TenantStreamRegistry);
                Assert.IsType<FileSnapshotStore<object>>(node.Coordinator.RuntimeServices.SnapshotStore);
                Assert.IsType<FileSagaStateStore<object>>(node.Coordinator.RuntimeServices.SagaStateStore);
            }
            finally
            {
                await node.DisposeAsync();
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CreateFromConfig_WithoutStorageProvider_DefaultsBrokerToFileAndPreservesResolvedServices()
    {
        var root = CreateTempDirectory();
        try
        {
            var configPath = Path.Combine(root, "beep.properties");
            var dataPath = Path.Combine(root, "data");
            var config = new BeepStreamConfigFile();
            config.Set("node.id", "mixed-provider-default-file-node");
            config.Set("storage.file.data.dir", dataPath);
            config.Set("checkpoint.provider", "file");
            config.Set("event.store.provider", "file");
            config.Set("offset.seeker.provider", "file");
            config.Set("schema.registry.provider", "file");
            config.Set("lock.provider", "file");
            config.Set("dlq.reprocessor.provider", "file");
            config.Set("tenant.registry.provider", "file");
            config.Set("snapshot.store.provider", "file");
            config.Set("saga.store.provider", "file");
            await config.SaveAsync(configPath);

            var node = Assert.IsType<BeepStreamingNode>(BeepStreaming.CreateFromConfig(configPath));
            try
            {
                Assert.Equal("StorageBacked", node.Coordinator.Broker.BrokerType);
                Assert.IsType<FileCheckpointStore>(node.Coordinator.RuntimeServices.CheckpointStore);
                Assert.IsType<FileEventStore>(node.Coordinator.RuntimeServices.EventStore);
                Assert.IsType<FileOffsetSeeker>(node.Coordinator.RuntimeServices.OffsetSeeker);
                Assert.IsType<FileSchemaRegistry>(node.Coordinator.RuntimeServices.SchemaRegistryStore);
                Assert.IsType<FileDistributedLock>(node.Coordinator.RuntimeServices.DistributedLock);
                Assert.IsType<FileDlqReprocessor>(node.Coordinator.RuntimeServices.DlqReprocessor);
                Assert.IsType<FileTenantStreamRegistry>(node.Coordinator.RuntimeServices.TenantStreamRegistry);
                Assert.IsType<FileSnapshotStore<object>>(node.Coordinator.RuntimeServices.SnapshotStore);
                Assert.IsType<FileSagaStateStore<object>>(node.Coordinator.RuntimeServices.SagaStateStore);
            }
            finally
            {
                await node.DisposeAsync();
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RuntimeFactory_CreateFromConfig_WiresExtendedRuntimeServiceBundle()
    {
        var root = CreateTempDirectory();
        try
        {
            var dataPath = Path.Combine(root, "data");
            var config = new BeepStreamConfigFile();
            config.Set("node.id", "runtime-file-node");
            config.Set("storage.provider", "file");
            config.Set("storage.file.data.dir", dataPath);
            config.Set("checkpoint.provider", "file");
            config.Set("event.store.provider", "file");
            config.Set("offset.seeker.provider", "file");
            config.Set("schema.registry.provider", "file");
            config.Set("lock.provider", "file");
            config.Set("dlq.reprocessor.provider", "file");
            config.Set("tenant.registry.provider", "file");
            config.Set("snapshot.store.provider", "file");
            config.Set("saga.store.provider", "file");

            var runtime = BeepStreamRuntimeFactory.Create(config);
            try
            {
                Assert.Equal("StorageBacked", runtime.BrokerAdapter.BrokerType);
                Assert.IsType<FileCheckpointStore>(runtime.Services.CheckpointStore);
                Assert.IsType<FileEventStore>(runtime.Services.EventStore);
                Assert.IsType<FileOffsetSeeker>(runtime.Services.OffsetSeeker);
                Assert.IsType<FileSchemaRegistry>(runtime.Services.SchemaRegistryStore);
                Assert.IsType<FileDistributedLock>(runtime.Services.DistributedLock);
                Assert.IsType<FileDlqReprocessor>(runtime.Services.DlqReprocessor);
                Assert.IsType<FileTenantStreamRegistry>(runtime.Services.TenantStreamRegistry);
                Assert.IsType<FileSnapshotStore<object>>(runtime.Services.SnapshotStore);
                Assert.IsType<FileSagaStateStore<object>>(runtime.Services.SagaStateStore);
                Assert.Same(runtime.Services.EventStore, runtime.Coordinator.RuntimeServices.EventStore);
            }
            finally
            {
                await runtime.Node.DisposeAsync();
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RuntimeFactory_CreateFromConfig_WithExplicitMemoryStorage_PreservesResolvedProviderServices()
    {
        var root = CreateTempDirectory();
        try
        {
            var dataPath = Path.Combine(root, "data");
            var config = new BeepStreamConfigFile();
            config.Set("node.id", "runtime-memory-node");
            config.Set("storage.provider", "memory");
            config.Set("storage.file.data.dir", dataPath);
            config.Set("checkpoint.provider", "file");
            config.Set("event.store.provider", "file");
            config.Set("offset.seeker.provider", "file");
            config.Set("schema.registry.provider", "file");
            config.Set("lock.provider", "file");
            config.Set("dlq.reprocessor.provider", "file");
            config.Set("tenant.registry.provider", "file");
            config.Set("snapshot.store.provider", "file");
            config.Set("saga.store.provider", "file");

            var runtime = BeepStreamRuntimeFactory.Create(config);
            try
            {
                Assert.IsType<InMemoryStorageProvider>(runtime.StorageProvider);
                Assert.IsType<FileCheckpointStore>(runtime.Services.CheckpointStore);
                Assert.IsType<FileEventStore>(runtime.Services.EventStore);
                Assert.IsType<FileOffsetSeeker>(runtime.Services.OffsetSeeker);
                Assert.IsType<FileSchemaRegistry>(runtime.Services.SchemaRegistryStore);
                Assert.IsType<FileDistributedLock>(runtime.Services.DistributedLock);
                Assert.IsType<FileDlqReprocessor>(runtime.Services.DlqReprocessor);
                Assert.IsType<FileTenantStreamRegistry>(runtime.Services.TenantStreamRegistry);
                Assert.IsType<FileSnapshotStore<object>>(runtime.Services.SnapshotStore);
                Assert.IsType<FileSagaStateStore<object>>(runtime.Services.SagaStateStore);
            }
            finally
            {
                await runtime.Node.DisposeAsync();
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RuntimeFactory_CreateFromConfig_WithoutStorageProvider_PersistsMessagesAcrossRuntimeRestart()
    {
        var root = CreateTempDirectory();
        try
        {
            var dataPath = Path.Combine(root, "data");
            var config = new BeepStreamConfigFile();
            config.Set("node.id", "runtime-restart-node");
            config.Set("storage.file.data.dir", dataPath);

            var descriptor = new TopicDescriptor
            {
                TopicName = "orders",
                Domain = "commerce",
                Aggregate = "order",
                EventName = "placed",
                OwnerService = "runtime-provider-parity-tests"
            };

            var payload = new OrderPlaced("ORD-001", "customer-42", 99.95m, DateTime.UtcNow);

            var firstRuntime = BeepStreamRuntimeFactory.Create(config);
            try
            {
                Assert.IsType<FileBasedStorageProvider>(firstRuntime.StorageProvider);

                await firstRuntime.Node.StartAsync();
                firstRuntime.Coordinator.RegisterTopic(descriptor);
                await firstRuntime.Coordinator.EnsureTopicAsync(descriptor.TopicName);

                var publishResult = await firstRuntime.Coordinator.PublishAsync(new EventEnvelope<OrderPlaced>
                {
                    Topic = descriptor.TopicName,
                    EventType = "commerce.order.placed",
                    PartitionKey = payload.CustomerId,
                    Payload = payload,
                    Source = "runtime-provider-parity-tests"
                });

                Assert.True(publishResult.Success);
            }
            finally
            {
                await DisposeRuntimeAsync(firstRuntime);
            }

            var secondRuntime = BeepStreamRuntimeFactory.Create(config);
            try
            {
                Assert.IsType<FileBasedStorageProvider>(secondRuntime.StorageProvider);

                await secondRuntime.Node.StartAsync();

                var topics = await secondRuntime.StorageProvider.ListTopicsAsync();
                Assert.Contains(descriptor.TopicName, topics);

                var restored = await ReadSingleAsync(secondRuntime.BrokerAdapter, descriptor.TopicName, "runtime-restart-check");
                Assert.Equal(descriptor.TopicName, restored.Topic);
                Assert.Equal(0, restored.Offset);

                var restoredPayload = JsonSerializer.Deserialize<OrderPlaced>(restored.PayloadBytes);
                Assert.NotNull(restoredPayload);
                Assert.Equal(payload.OrderId, restoredPayload.OrderId);
                Assert.Equal(payload.CustomerId, restoredPayload.CustomerId);
                Assert.Equal(payload.Total, restoredPayload.Total);
            }
            finally
            {
                await DisposeRuntimeAsync(secondRuntime);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RuntimeFactory_Create_DefaultOptions_UsesFileBackedDefaults()
    {
        var root = CreateTempDirectory();
        var previousDataDir = Environment.GetEnvironmentVariable("BEEP_DATA_DIR");
        try
        {
            var dataPath = Path.Combine(root, "runtime-defaults-data");
            Environment.SetEnvironmentVariable("BEEP_DATA_DIR", dataPath);

            var runtime = BeepStreamRuntimeFactory.Create(new BeepStreamingOptions
            {
                InstanceId = "runtime-default-file-node"
            });

            try
            {
                Assert.Equal("StorageBacked", runtime.BrokerAdapter.BrokerType);
                Assert.IsType<FileBasedStorageProvider>(runtime.StorageProvider);
                Assert.IsType<FileCheckpointStore>(runtime.Services.CheckpointStore);
                Assert.IsType<FileEventStore>(runtime.Services.EventStore);
                Assert.IsType<FileOutboxStore>(runtime.Services.OutboxStore);
                Assert.IsType<FileOffsetSeeker>(runtime.Services.OffsetSeeker);
                Assert.IsType<FileDistributedLock>(runtime.Services.DistributedLock);
                Assert.IsType<FileTenantStreamRegistry>(runtime.Services.TenantStreamRegistry);
                Assert.IsType<FileSnapshotStore<object>>(runtime.Services.SnapshotStore);
            }
            finally
            {
                await runtime.Node.DisposeAsync();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("BEEP_DATA_DIR", previousDataDir);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CreateFromConfig_UnsupportedLagMonitorProvider_FailsFastAtStartup()
    {
        var root = CreateTempDirectory();
        try
        {
            var configPath = Path.Combine(root, "beep.properties");
            var dataPath = Path.Combine(root, "data");
            var config = new BeepStreamConfigFile();
            config.Set("node.id", "invalid-lag-node");
            config.Set("storage.provider", "file");
            config.Set("storage.file.data.dir", dataPath);
            config.Set("lag.monitor.provider", "file");
            await config.SaveAsync(configPath);

            var exception = Assert.Throws<InvalidOperationException>(() => BeepStreaming.CreateFromConfig(configPath));
            Assert.Contains("lag.monitor.provider", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Validate_ReportsExtendedProviderAndTierProviderIssues()
    {
        var config = new BeepStreamConfigFile();
        config.Set("storage.provider", "file");
        config.Set("storage.file.data.dir", "./data");
        config.Set("checkpoint.provider", "bogus");
        config.Set("snapshot.store.provider", "bogus");
        config.Set("lag.monitor.provider", "file");
        config.Set("tier.enabled", true);
        config.Set("tier.object.store.provider", "bogus");

        var issues = config.Validate();

        Assert.Contains(issues, issue => issue.Contains("checkpoint.provider", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, issue => issue.Contains("snapshot.store.provider", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, issue => issue.Contains("lag.monitor.provider=file", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, issue => issue.Contains("tier.object.store.provider", StringComparison.OrdinalIgnoreCase));
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-runtime-provider-parity", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static async Task<BrokerMessage> ReadSingleAsync(IBrokerAdapter broker, string topic, string consumerGroupId)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        try
        {
            await foreach (var message in broker.SubscribeAsync(new BrokerSubscribeRequest
            {
                Topic = topic,
                ConsumerGroupId = consumerGroupId,
                AutoCommit = true
            }, cts.Token))
            {
                return message;
            }
        }
        catch (OperationCanceledException)
        {
        }

        throw new TimeoutException($"Timed out waiting for a message on topic '{topic}'.");
    }

    private static async Task DisposeRuntimeAsync(BeepStreamRuntime runtime)
    {
        try
        {
            await runtime.Node.DisposeAsync();
        }
        finally
        {
            await runtime.StorageProvider.DisposeAsync();
        }
    }

    private sealed record OrderPlaced(string OrderId, string CustomerId, decimal Total, DateTime PlacedAt);
}