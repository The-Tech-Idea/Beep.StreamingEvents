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
public sealed class AdminClusterConfigRegressionTest
{
    [Fact]
    public async Task GetClusterConfigAsync_ProjectsControllerConfigAcrossManagedClusterNodes()
    {
        var nodeAdminManager = Substitute.For<INodeAdminManager>();
        var configs = CreateConfigs();

        nodeAdminManager.GetNodeSummariesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<NodeSummaryDto>>(BuildNodeSummaries(configs)));

        nodeAdminManager.LoadNodeConfigAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<BeepStreamConfigFile?>(configs[call.ArgAt<string>(0)].Clone()));

        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.DescribeClusterAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<ClusterInfo>(new InvalidOperationException("admin unavailable")));

        var service = CreateService(nodeAdminManager, brokerAdminClient);

        var result = await service.GetClusterConfigAsync();

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("node-1", result.Value!.SourceNodeId);
        Assert.Equal("ControllerBroker", result.Value.SourceNodeRole);
        Assert.Equal("cluster-a", result.Value.ClusterId);
        Assert.Equal(3, result.Value.RegisteredNodeCount);
        Assert.Equal(2, result.Value.ManagedNodeCount);
        Assert.Equal(3, result.Value.ReplicationFactor);
        Assert.Equal(2, result.Value.MinInSyncReplicas);
        Assert.True(result.Value.EnableAutoFailover);
        Assert.False(result.Value.AllowUncleanLeaderElection);
        Assert.Equal(6, result.Value.DefaultPartitionCount);
        Assert.Equal(2, result.Value.DefaultTopicReplicationFactor);
        Assert.Equal("5d", result.Value.DefaultTopicRetentionPeriod);
        Assert.True(result.Value.DefaultTopicIsCompacted);
        Assert.Equal(2_097_152, result.Value.StorageFileSegmentMaxBytes);
        Assert.Equal(8192, result.Value.StorageFileIndexInterval);
    }

    [Fact]
    public async Task UpdateClusterConfigAsync_PersistsSettingsAcrossManagedClusterNodesOnly()
    {
        var nodeAdminManager = Substitute.For<INodeAdminManager>();
        var configs = CreateConfigs();

        nodeAdminManager.GetNodeSummariesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<NodeSummaryDto>>(BuildNodeSummaries(configs)));

        nodeAdminManager.LoadNodeConfigAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<BeepStreamConfigFile?>(configs[call.ArgAt<string>(0)].Clone()));

        nodeAdminManager.SaveNodeConfigAsync(Arg.Any<string>(), Arg.Any<BeepStreamConfigFile>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var nodeId = call.ArgAt<string>(0);
                var config = call.ArgAt<BeepStreamConfigFile>(1).Clone();
                configs[nodeId] = config;
                return Task.FromResult(NodeAdminResult.Ok(nodeId, $"(db:{nodeId})"));
            });

        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.DescribeClusterAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<ClusterInfo>(new InvalidOperationException("admin unavailable")));

        var service = CreateService(nodeAdminManager, brokerAdminClient);

        var result = await service.UpdateClusterConfigAsync(new ClusterConfigUpdateDto
        {
            SourceNodeId = "node-1",
            ClusterId = "cluster-renamed",
            ReplicationFactor = 2,
            MinInSyncReplicas = 2,
            EnableAutoFailover = false,
            AllowUncleanLeaderElection = true,
            DefaultPartitionCount = 8,
            DefaultTopicReplicationFactor = 2,
            DefaultTopicRetentionPeriod = "12h",
            DefaultTopicIsCompacted = true,
            StorageFileSegmentMaxBytes = 4_194_304,
            StorageFileIndexInterval = 16_384,
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("cluster-renamed", result.Value!.ClusterId);
        Assert.Equal(2, result.Value.ManagedNodeCount);
        Assert.False(result.Value.EnableAutoFailover);
        Assert.True(result.Value.AllowUncleanLeaderElection);
        Assert.Equal(8, result.Value.DefaultPartitionCount);
        Assert.Equal(2, result.Value.DefaultTopicReplicationFactor);
        Assert.Equal("12h", result.Value.DefaultTopicRetentionPeriod);
        Assert.True(result.Value.DefaultTopicIsCompacted);
        Assert.Equal(4_194_304, result.Value.StorageFileSegmentMaxBytes);
        Assert.Equal(16_384, result.Value.StorageFileIndexInterval);

        Assert.Equal("cluster-renamed", configs["node-1"].GetString("cluster.id"));
        Assert.Equal("cluster-renamed", configs["node-2"].GetString("cluster.id"));
        Assert.Equal("cluster-b", configs["node-x"].GetString("cluster.id"));
        Assert.Equal(2, configs["node-1"].GetInt("cluster.replication.factor"));
        Assert.Equal(2, configs["node-1"].GetInt("replication.factor"));
        Assert.Equal(2, configs["node-2"].GetInt("replication.min.insync.replicas"));
        Assert.False(configs["node-1"].GetBool("cluster.auto.failover", true));
        Assert.True(configs["node-2"].GetBool("replication.unclean.leader.election", false));
        Assert.Equal(8, configs["node-1"].GetInt("node.default.partition.count"));
        Assert.Equal(2, configs["node-2"].GetInt("node.topic.replication.factor"));
        Assert.Equal("12h", configs["node-1"].GetString("node.topic.retention.period"));
        Assert.True(configs["node-2"].GetBool("node.topic.compacted", false));
        Assert.Equal(4_194_304, configs["node-1"].GetLong("storage.file.segment.max.bytes"));
        Assert.Equal(16_384, configs["node-2"].GetInt("storage.file.index.interval"));
        Assert.Equal(2, configs["node-x"].GetInt("node.default.partition.count"));
        Assert.Equal("2d", configs["node-x"].GetString("node.topic.retention.period"));
        Assert.Equal(1_048_576, configs["node-x"].GetLong("storage.file.segment.max.bytes"));
        Assert.Equal(2048, configs["node-x"].GetInt("storage.file.index.interval"));

        _ = nodeAdminManager.Received(1).SaveNodeConfigAsync("node-1", Arg.Any<BeepStreamConfigFile>(), Arg.Any<CancellationToken>());
        _ = nodeAdminManager.Received(1).SaveNodeConfigAsync("node-2", Arg.Any<BeepStreamConfigFile>(), Arg.Any<CancellationToken>());
        _ = nodeAdminManager.DidNotReceive().SaveNodeConfigAsync("node-x", Arg.Any<BeepStreamConfigFile>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateTopicAsync_UsesPersistedClusterTopicDefaultsWhenOverridesOmitted()
    {
        var nodeAdminManager = Substitute.For<INodeAdminManager>();
        var configs = CreateConfigs();

        nodeAdminManager.GetNodeSummariesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<NodeSummaryDto>>(BuildNodeSummaries(configs)));

        nodeAdminManager.LoadNodeConfigAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<BeepStreamConfigFile?>(configs[call.ArgAt<string>(0)].Clone()));

        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.DescribeClusterAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<ClusterInfo>(new InvalidOperationException("admin unavailable")));

        var storageProvider = Substitute.For<IStreamStorageProvider>();
        storageProvider.CreateTopicAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<TopicStorageConfig>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var service = CreateService(nodeAdminManager, brokerAdminClient, storageProvider);

        var result = await service.CreateTopicAsync(new TopicCreateViewModel
        {
            TopicName = "orders"
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(6, result.Value!.PartitionCount);
        Assert.Equal(2, result.Value.ReplicationFactor);

        _ = storageProvider.Received(1).CreateTopicAsync(
            "orders",
            Arg.Is<int>(partitionCount => partitionCount == 6),
            Arg.Is<TopicStorageConfig>(config =>
                config.RetentionPeriod == TimeSpan.FromDays(5) &&
                config.MaxSizeBytes == 1_048_576 &&
                config.IsCompacted &&
                config.ReplicationFactor == 2),
            Arg.Any<CancellationToken>());
    }

    private static IReadOnlyList<NodeSummaryDto> BuildNodeSummaries(IReadOnlyDictionary<string, BeepStreamConfigFile> configs)
        =>
        [
            new NodeSummaryDto { NodeId = "node-1", ClusterId = configs["node-1"].GetString("cluster.id"), Role = "ControllerBroker", Host = "localhost", Port = 9091 },
            new NodeSummaryDto { NodeId = "node-2", ClusterId = configs["node-2"].GetString("cluster.id"), Role = "Broker", Host = "localhost", Port = 9092 },
            new NodeSummaryDto { NodeId = "node-x", ClusterId = configs["node-x"].GetString("cluster.id"), Role = "Broker", Host = "localhost", Port = 9191 },
        ];

    private static Dictionary<string, BeepStreamConfigFile> CreateConfigs()
    {
        return new Dictionary<string, BeepStreamConfigFile>(StringComparer.OrdinalIgnoreCase)
        {
            ["node-1"] = CreateConfig("node-1", "cluster-a", 3, 2, enableAutoFailover: true, allowUncleanLeaderElection: false, defaultPartitionCount: 6, defaultTopicReplicationFactor: 2, defaultTopicRetentionPeriod: "5d", defaultTopicIsCompacted: true, defaultTopicMaxSizeBytes: 1_048_576, storageFileSegmentMaxBytes: 2_097_152, storageFileIndexInterval: 8192),
            ["node-2"] = CreateConfig("node-2", "cluster-a", 3, 2, enableAutoFailover: true, allowUncleanLeaderElection: false, defaultPartitionCount: 6, defaultTopicReplicationFactor: 2, defaultTopicRetentionPeriod: "5d", defaultTopicIsCompacted: true, defaultTopicMaxSizeBytes: 1_048_576, storageFileSegmentMaxBytes: 2_097_152, storageFileIndexInterval: 8192),
            ["node-x"] = CreateConfig("node-x", "cluster-b", 1, 1, enableAutoFailover: true, allowUncleanLeaderElection: false, defaultPartitionCount: 2, defaultTopicReplicationFactor: 1, defaultTopicRetentionPeriod: "2d", defaultTopicIsCompacted: false, defaultTopicMaxSizeBytes: 2_048, storageFileSegmentMaxBytes: 1_048_576, storageFileIndexInterval: 2048),
        };
    }

    private static BeepStreamConfigFile CreateConfig(
        string nodeId,
        string clusterId,
        int replicationFactor,
        int minInSyncReplicas,
        bool enableAutoFailover,
        bool allowUncleanLeaderElection,
        int defaultPartitionCount,
        int defaultTopicReplicationFactor,
        string defaultTopicRetentionPeriod,
        bool defaultTopicIsCompacted,
        long defaultTopicMaxSizeBytes,
        long storageFileSegmentMaxBytes,
        int storageFileIndexInterval)
    {
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", nodeId);
        config.SetNormalized("cluster.id", clusterId);
        config.Set("cluster.enabled", true);
        config.Set("cluster.replication.factor", replicationFactor);
        config.Set("replication.factor", replicationFactor);
        config.Set("replication.min.insync.replicas", minInSyncReplicas);
        config.Set("cluster.auto.failover", enableAutoFailover);
        config.Set("replication.unclean.leader.election", allowUncleanLeaderElection);
        config.Set("node.default.partition.count", defaultPartitionCount);
        config.Set("node.topic.replication.factor", defaultTopicReplicationFactor);
        config.Set("node.topic.retention.period", defaultTopicRetentionPeriod);
        config.Set("node.topic.compacted", defaultTopicIsCompacted);
        config.Set("node.topic.max.size.bytes", defaultTopicMaxSizeBytes);
        config.Set("storage.provider", "file");
        config.Set("storage.file.data.dir", $"./data/{nodeId}");
        config.Set("storage.file.segment.max.bytes", storageFileSegmentMaxBytes);
        config.Set("storage.file.index.interval", storageFileIndexInterval);
        return config;
    }

    private static StreamingAdminService CreateService(INodeAdminManager nodeAdminManager, IBrokerAdminClient brokerAdminClient, IStreamStorageProvider? storageProvider = null)
    {
        return new StreamingAdminService(
            Substitute.For<IStreamingAdminStorageService>(),
            Substitute.For<IStreamingAdminMessageService>(),
            Substitute.For<IStreamingAdminConsumerService>(),
            Substitute.For<IStreamingAdminSchemaService>(),
            Substitute.For<IStreamingAdminTenantService>(),
            Substitute.For<IStreamingAdminSecurityService>(),
            Substitute.For<IStreamRuntimeReadModel>(),
            brokerAdminClient,
            Substitute.For<ISubscriptionAdminService>(),
            new TestLogger<StreamingAdminService>(),
            Substitute.For<ISagaStateStore<object>>(),
            storageProvider ?? Substitute.For<IStreamStorageProvider>(),
            nodeAdminManager: nodeAdminManager);
    }
}