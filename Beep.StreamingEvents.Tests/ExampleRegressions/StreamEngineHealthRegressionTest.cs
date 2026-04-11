using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Health;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class StreamEngineHealthRegressionTest
{
    [Fact]
    public async Task CheckAsync_NoClusterHealthSources_ReturnsLocalRuntimeWarning()
    {
        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();
        await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);

        var contributor = new StreamEngineHealthContributor(storage: storage);

        var result = await contributor.CheckAsync();

        Assert.Equal(HealthStatus.Warning, result.Status);
        Assert.Contains("local runtime only", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1 topic", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cluster liveness not configured", result.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CheckAsync_WatchdogSnapshots_DescribeRuntimeView()
    {
        var watchdog = Substitute.For<IStreamWatchdog>();
        watchdog.GetAllHealth().Returns(new Dictionary<string, NodeHealthSnapshot>
        {
            ["node-1"] = new() { NodeId = "node-1", Status = NodeStatus.Running },
            ["node-2"] = new() { NodeId = "node-2", Status = NodeStatus.Suspect }
        });

        var contributor = new StreamEngineHealthContributor(watchdog: watchdog);

        var result = await contributor.CheckAsync();

        Assert.Equal(HealthStatus.Warning, result.Status);
        Assert.Contains("watchdog runtime view", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1/2 nodes running", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1 suspect", result.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CheckAsync_ClusterFallback_DoesNotTurnStorageFailureIntoEngineFailure()
    {
        var storage = Substitute.For<IStreamStorageProvider>();
        storage.ListTopicsAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<IReadOnlyList<string>>(new InvalidOperationException("storage down")));

        var cluster = Substitute.For<IBeepStreamCluster>();
        cluster.GetHealth().Returns(new ClusterHealthSnapshot
        {
            ClusterId = "cluster-1",
            Status = ClusterStatus.Running,
            TotalNodes = 2,
            HealthyNodes = 2,
            FaultedNodes = 0,
            NodeSnapshots = Array.Empty<NodeHealthSnapshot>()
        });

        var contributor = new StreamEngineHealthContributor(cluster: cluster, storage: storage);

        var result = await contributor.CheckAsync();

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("cluster projection fallback", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("topic count unavailable", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("2/2 nodes healthy", result.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CheckAsync_DegradedClusterProjection_ReturnsWarning()
    {
        var cluster = Substitute.For<IBeepStreamCluster>();
        cluster.GetHealth().Returns(new ClusterHealthSnapshot
        {
            ClusterId = "cluster-1",
            Status = ClusterStatus.Degraded,
            TotalNodes = 3,
            HealthyNodes = 3,
            FaultedNodes = 0,
            NodeSnapshots = Array.Empty<NodeHealthSnapshot>()
        });

        var contributor = new StreamEngineHealthContributor(cluster: cluster);

        var result = await contributor.CheckAsync();

        Assert.Equal(HealthStatus.Warning, result.Status);
        Assert.Contains("cluster projection fallback", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cluster status=Degraded", result.Detail, StringComparison.OrdinalIgnoreCase);
    }
}