using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Admin.Storage;
using TheTechIdea.Beep.StreamandEvents.Admin.Tenants;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class NodeHealthMetricsRegressionTest
{
    [Fact]
    public async Task GetHealth_AggregatesRuntimeCountersAndLagProjection()
    {
        var lagMonitor = Substitute.For<IConsumerLagMonitor>();
        lagMonitor.GetAllLagsAsync(Arg.Any<CancellationToken>()).Returns(
            Task.FromResult<IReadOnlyList<ConsumerGroupLagReport>>(
            new List<ConsumerGroupLagReport>
            {
                new ConsumerGroupLagReport
                {
                    ConsumerGroup = "orders-workers",
                    Snapshots =
                    [
                        new LagSnapshot
                        {
                            Topic = "orders",
                            Partition = 0,
                            ConsumerGroup = "orders-workers",
                            CommittedOffset = 0,
                            HighWatermark = 1,
                        }
                    ]
                }
            }));

        var runtime = BeepStreamRuntimeFactory.Create(new BeepStreamingOptions
        {
            StorageProvider = new InMemoryStorageProvider(),
            ConsumerLagMonitor = lagMonitor,
        });

        try
        {
            await runtime.Node.StartAsync();

            var descriptor = new TopicDescriptor { TopicName = "orders", PartitionCount = 1 };
            runtime.Coordinator.RegisterTopic(descriptor);
            await runtime.Coordinator.EnsureTopicAsync(descriptor.TopicName);

            var processed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var consumeCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var consumeTask = runtime.Coordinator.ConsumeAsync<OrderMessage>(
                new SubscriptionDescriptor
                {
                    TopicName = descriptor.TopicName,
                    GroupPolicy = new ConsumerGroupPolicy { GroupId = "orders-workers" }
                },
                (received, cancellationToken) =>
                {
                    processed.TrySetResult(true);
                    return Task.FromResult(EventProcessingResult.Success(
                        received.Envelope.EventId,
                        received.Envelope.Topic,
                        TimeSpan.Zero));
                },
                cancellationToken: consumeCts.Token);

            var publishResult = await runtime.Coordinator.PublishAsync(new EventEnvelope<OrderMessage>
            {
                EventId = Guid.NewGuid().ToString("N"),
                EventType = "OrderAccepted",
                Topic = descriptor.TopicName,
                Payload = new OrderMessage("A-100", 42m)
            });

            Assert.True(publishResult.Success);

            var completedTask = await Task.WhenAny(processed.Task, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.Same(processed.Task, completedTask);

            consumeCts.Cancel();
            await consumeTask;

            var health = runtime.Node.GetHealth();

            Assert.Equal(1, health.TotalMessagesIn);
            Assert.Equal(1, health.TotalMessagesOut);
            Assert.True(health.IngressBytes > 0);
            Assert.True(health.EgressBytes > 0);
            Assert.Equal(1, health.PendingMessages);
            Assert.Equal(1, health.ActiveConsumerGroups);
        }
        finally
        {
            await runtime.Node.DisposeAsync();
        }
    }

    [Fact]
    public async Task GetHealth_FileStorageReportsStoredAndDiskMetrics()
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), $"beep-node-health-{Guid.NewGuid():N}");
        var runtime = BeepStreamRuntimeFactory.Create(new BeepStreamingOptions
        {
            StorageProvider = new FileBasedStorageProvider(dataDirectory)
        });

        try
        {
            await runtime.Node.StartAsync();

            var descriptor = new TopicDescriptor { TopicName = "orders", PartitionCount = 1 };
            runtime.Coordinator.RegisterTopic(descriptor);
            await runtime.Coordinator.EnsureTopicAsync(descriptor.TopicName);

            var publishResult = await runtime.Coordinator.PublishAsync(new EventEnvelope<OrderMessage>
            {
                EventId = Guid.NewGuid().ToString("N"),
                EventType = "OrderAccepted",
                Topic = descriptor.TopicName,
                Payload = new OrderMessage("B-200", 84m)
            });

            Assert.True(publishResult.Success);

            var health = runtime.Node.GetHealth();

            Assert.True(health.StoredBytes > 0);
            Assert.True(health.DiskCapacityBytes > 0);
            Assert.True(health.DiskFreeBytes > 0);
            Assert.True(health.DiskCapacityBytes >= health.StoredBytes);
        }
        finally
        {
            await runtime.Node.DisposeAsync();
            TryDeleteDirectory(dataDirectory);
        }
    }

    [Fact]
    public async Task GetNodeHealthAsync_MapsExtendedSnapshotFieldsFromWatchdog()
    {
        var watchdog = Substitute.For<IStreamWatchdog>();
        watchdog.GetAllHealth().Returns(new System.Collections.Generic.Dictionary<string, NodeHealthSnapshot>
        {
            ["node-1"] = new()
            {
                NodeId = "node-1",
                Status = NodeStatus.Running,
                TotalMessagesIn = 12,
                TotalMessagesOut = 10,
                IngressBytes = 2048,
                EgressBytes = 1024,
                PendingMessages = 2,
                StoredBytes = 4096,
                DiskCapacityBytes = 8192,
                DiskFreeBytes = 3072,
                ActiveConsumerGroups = 1,
            }
        });

        var service = CreateAdminService();
        service.SetWatchdog(watchdog);

        var result = await service.GetNodeHealthAsync();

        Assert.True(result.IsSuccess);
        var health = Assert.Single(result.Value!);
        Assert.Equal(2048, health.IngressBytes);
        Assert.Equal(1024, health.EgressBytes);
        Assert.Equal(8192, health.DiskCapacityBytes);
        Assert.Equal(3072, health.DiskFreeBytes);
    }

    private static StreamingAdminService CreateAdminService()
    {
        return new StreamingAdminService(
            Substitute.For<IStreamingAdminStorageService>(),
            Substitute.For<IStreamingAdminMessageService>(),
            Substitute.For<IStreamingAdminConsumerService>(),
            Substitute.For<IStreamingAdminSchemaService>(),
            Substitute.For<IStreamingAdminTenantService>(),
            Substitute.For<IStreamingAdminSecurityService>(),
            Substitute.For<IStreamRuntimeReadModel>(),
            Substitute.For<IBrokerAdminClient>(),
            Substitute.For<ISubscriptionAdminService>(),
            new TestLogger<StreamingAdminService>(),
            Substitute.For<ISagaStateStore<object>>(),
            Substitute.For<IStreamStorageProvider>());
    }

    private static void TryDeleteDirectory(string path)
    {
        if (!Directory.Exists(path))
            return;

        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed record OrderMessage(string OrderId, decimal Total);
}