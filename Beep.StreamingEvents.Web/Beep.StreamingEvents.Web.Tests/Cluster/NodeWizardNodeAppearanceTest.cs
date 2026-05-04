using Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Cluster;

public sealed class NodeWizardNodeAppearanceTest
{
    [Fact]
    public async Task WaitForNodeAppearanceAsync_ReturnsNodeAfterPolling()
    {
        var polls = 0;
        using var httpClient = new HttpClient();
        var service = new NodeWizardConnectivityService(httpClient, new PassThroughPortProbe());

        var result = await service.WaitForNodeAppearanceAsync(
            "node-broker-2",
            _ =>
            {
                polls++;
                IReadOnlyList<NodeSummaryDto> nodes = polls < 2
                    ? [CreateNode("node-broker-1")]
                    : [CreateNode("node-broker-1"), CreateNode("node-broker-2", "Running")];
                return Task.FromResult(OperationResult<IReadOnlyList<NodeSummaryDto>>.Ok(nodes));
            },
            timeout: TimeSpan.FromSeconds(1),
            pollInterval: TimeSpan.Zero);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Node);
        Assert.Equal("node-broker-2", result.Node!.NodeId);
        Assert.True(result.Attempts >= 2);
    }

    [Fact]
    public async Task WaitForNodeAppearanceAsync_TimesOutWhenNodeNeverAppears()
    {
        using var httpClient = new HttpClient();
        var service = new NodeWizardConnectivityService(httpClient, new PassThroughPortProbe());

        var result = await service.WaitForNodeAppearanceAsync(
            "node-broker-2",
            _ => Task.FromResult(OperationResult<IReadOnlyList<NodeSummaryDto>>.Ok((IReadOnlyList<NodeSummaryDto>)[CreateNode("node-broker-1")])),
            timeout: TimeSpan.FromMilliseconds(20),
            pollInterval: TimeSpan.FromMilliseconds(1));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Node);
        Assert.Equal(NodeWizardValidationSeverity.Error, result.Severity);
        Assert.Contains("did not appear", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static NodeSummaryDto CreateNode(string nodeId, string status = "Running")
        => new()
        {
            NodeId = nodeId,
            ClusterId = "cluster-alpha",
            Role = "Broker",
            Status = status,
            Host = "localhost",
            Port = 9091,
            Url = $"http://localhost:{(nodeId.EndsWith("2", StringComparison.Ordinal) ? 9092 : 9091)}",
            StorageProvider = "file",
            ClusterSeedCount = 1,
            ReplicationFactor = 1,
            AssignedPartitionCount = 0,
        };

    private sealed class PassThroughPortProbe : INodeWizardPortProbe
    {
        public bool TryBindLocalPort(int port, out string? errorMessage)
        {
            errorMessage = null;
            return true;
        }
    }
}