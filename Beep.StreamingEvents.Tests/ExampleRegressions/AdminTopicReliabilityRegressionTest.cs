using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Admin.Storage;
using TheTechIdea.Beep.StreamandEvents.Admin.Tenants;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class AdminTopicReliabilityRegressionTest
{
    [Fact]
    public async Task GetTopicsAsync_StorageFailure_LogsWarning_AndFallsBackToRuntimeReadModel()
    {
        var storage = Substitute.For<IStreamStorageProvider>();
        storage.ListTopicsAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<IReadOnlyList<string>>(new InvalidOperationException("storage unavailable")));

        var runtimeReadModel = Substitute.For<IStreamRuntimeReadModel>();
        runtimeReadModel.AllTopics.Returns(new[]
        {
            new TopicDescriptor
            {
                TopicName = "orders",
                PartitionCount = 3,
                ReplicationFactor = 2
            }
        });

        var logger = new TestLogger<StreamingAdminService>();
        var service = CreateService(storage, runtimeReadModel: runtimeReadModel, logger: logger);

        var result = await service.GetTopicsAsync(new PaginationRequest());

        Assert.True(result.IsSuccess);
        var topic = Assert.Single(result.Value!.Items);
        Assert.Equal("orders", topic.Name);
        Assert.Equal(3, topic.PartitionCount);
        Assert.Equal(2, topic.ReplicationFactor);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning &&
            entry.Message.Contains("falling back to runtime read model", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetTopicDetailAsync_BrokerAdminUnavailable_LogsWarning_AndFallsBackToRuntimeReadModel()
    {
        var storage = Substitute.For<IStreamStorageProvider>();
        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.DescribeTopicAsync("orders", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<TopicPartitionInfo>(new InvalidOperationException("admin unavailable")));

        var runtimeReadModel = Substitute.For<IStreamRuntimeReadModel>();
        runtimeReadModel.AllTopics.Returns(new[]
        {
            new TopicDescriptor
            {
                TopicName = "orders",
                PartitionCount = 4,
                ReplicationFactor = 2
            }
        });

        var logger = new TestLogger<StreamingAdminService>();
        var service = CreateService(storage, runtimeReadModel, brokerAdminClient, logger);

        var result = await service.GetTopicDetailAsync("orders");

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Value!.PartitionCount);
        Assert.Equal(2, result.Value.ReplicationFactor);
        Assert.Empty(result.Value.Partitions);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning &&
            entry.Message.Contains("broker admin client unavailable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetTopicDetailAsync_MetadataLookupFailure_LogsWarning_AndReturnsBrokerDetail()
    {
        var storage = Substitute.For<IStreamStorageProvider>();
        storage.GetTopicMetadataAsync("orders", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<StoredTopicMetadata>(new InvalidOperationException("metadata unsupported")));

        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.DescribeTopicAsync("orders", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TopicPartitionInfo
            {
                TopicName = "orders",
                ReplicationFactor = 3,
                Partitions = new[]
                {
                    new PartitionInfo { Partition = 0, Leader = 1, Replicas = new[] { 1, 2, 3 }, Isr = new[] { 1, 2, 3 } }
                },
                Configs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["cleanup.policy"] = "delete"
                }
            }));

        var logger = new TestLogger<StreamingAdminService>();
        var service = CreateService(storage, brokerAdminClient: brokerAdminClient, logger: logger);

        var result = await service.GetTopicDetailAsync("orders");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.PartitionCount);
        Assert.Equal(3, result.Value.ReplicationFactor);
        Assert.Null(result.Value.RetentionPolicy);
        Assert.Single(result.Value.Partitions);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning &&
            entry.Message.Contains("continuing without retention details", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetClusterSummaryAsync_BrokerAdminUnavailable_LogsWarning_AndReturnsInMemorySummary()
    {
        var storage = Substitute.For<IStreamStorageProvider>();
        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.DescribeClusterAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<ClusterInfo>(new InvalidOperationException("admin unavailable")));

        var runtimeReadModel = Substitute.For<IStreamRuntimeReadModel>();
        runtimeReadModel.AllTopics.Returns(new[]
        {
            new TopicDescriptor { TopicName = "orders" },
            new TopicDescriptor { TopicName = "payments" }
        });

        var logger = new TestLogger<StreamingAdminService>();
        var service = CreateService(storage, runtimeReadModel, brokerAdminClient, logger);

        var result = await service.GetClusterSummaryAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal("in-memory", result.Value!.ClusterId);
        Assert.Equal(2, result.Value.TopicCount);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning &&
            entry.Message.Contains("in-memory cluster summary", StringComparison.OrdinalIgnoreCase));
    }

    private static StreamingAdminService CreateService(
        IStreamStorageProvider storageProvider,
        IStreamRuntimeReadModel? runtimeReadModel = null,
        IBrokerAdminClient? brokerAdminClient = null,
        TestLogger<StreamingAdminService>? logger = null)
    {
        return new StreamingAdminService(
            Substitute.For<IStreamingAdminStorageService>(),
            Substitute.For<IStreamingAdminMessageService>(),
            Substitute.For<IStreamingAdminConsumerService>(),
            Substitute.For<IStreamingAdminSchemaService>(),
            Substitute.For<IStreamingAdminTenantService>(),
            Substitute.For<IStreamingAdminSecurityService>(),
            runtimeReadModel ?? Substitute.For<IStreamRuntimeReadModel>(),
            brokerAdminClient ?? Substitute.For<IBrokerAdminClient>(),
            Substitute.For<ISubscriptionAdminService>(),
            logger ?? new TestLogger<StreamingAdminService>(),
            Substitute.For<ISagaStateStore<object>>(),
            storageProvider);
    }
}