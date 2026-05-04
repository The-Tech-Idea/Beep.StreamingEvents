using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class AdminNodeLifecycleRegressionTest
{
    [Fact]
    public async Task RestartNodeAsync_PreservesNodeId_AndReturnsSuccess()
    {
        var cluster = Assert.IsType<BeepStreamingCluster>(
            BeepStreaming.CreateInMemoryCluster(nodeCount: 1, replicationFactor: 1, clusterId: "cluster-admin-restart"));

        try
        {
            await cluster.StartAsync();

            var original = Assert.IsType<BeepStreamingNode>(Assert.Single(cluster.Nodes));
            var initialIncarnation = original.Incarnation;
            var service = new StreamingAdminNodeLifecycleService(cluster);

            var result = await service.RestartNodeAsync(original.NodeId);

            Assert.True(result.IsSuccess);
            Assert.Equal(original.NodeId, result.Value?.NodeId);

            var restarted = Assert.IsType<BeepStreamingNode>(Assert.Single(cluster.Nodes));
            Assert.Equal(original.NodeId, restarted.NodeId);
            Assert.True(restarted.Incarnation > initialIncarnation);
        }
        finally
        {
            await cluster.DisposeAsync();
        }
    }

    [Fact]
    public async Task DecommissionNodeAsync_RemovesNodeFromCluster_AndReturnsSuccess()
    {
        var cluster = Assert.IsType<BeepStreamingCluster>(
            BeepStreaming.CreateInMemoryCluster(nodeCount: 2, replicationFactor: 1, clusterId: "cluster-admin-remove"));

        try
        {
            await cluster.StartAsync();

            var nodeToRemove = Assert.IsType<BeepStreamingNode>(cluster.Nodes[1]);
            var service = new StreamingAdminNodeLifecycleService(cluster);

            var result = await service.DecommissionNodeAsync(nodeToRemove.NodeId);

            Assert.True(result.IsSuccess);
            Assert.Equal(nodeToRemove.NodeId, result.Value?.NodeId);
            Assert.Single(cluster.Nodes);
            Assert.DoesNotContain(cluster.Nodes, node => node.NodeId == nodeToRemove.NodeId);
        }
        finally
        {
            await cluster.DisposeAsync();
        }
    }

    [Fact]
    public async Task ReassignNodePartitionsAsync_ReturnsSuccess_ForExistingNode()
    {
        var cluster = Assert.IsType<BeepStreamingCluster>(
            BeepStreaming.CreateInMemoryCluster(nodeCount: 2, replicationFactor: 1, clusterId: "cluster-admin-reassign"));

        try
        {
            await cluster.StartAsync();

            var targetNode = Assert.IsType<BeepStreamingNode>(cluster.Nodes[1]);
            var service = new StreamingAdminNodeLifecycleService(cluster);

            var result = await service.ReassignNodePartitionsAsync(targetNode.NodeId);

            Assert.True(result.IsSuccess);
            Assert.Equal(targetNode.NodeId, result.Value?.NodeId);
            Assert.Equal(ClusterStatus.Running, cluster.Status);
        }
        finally
        {
            await cluster.DisposeAsync();
        }
    }
}