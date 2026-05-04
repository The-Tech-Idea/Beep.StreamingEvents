using Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Cluster;

public sealed class NodeWizardValidationTest
{
    [Fact]
    public void ValidateType_ControllerBrokerWarnsWhenControllerCountBecomesEven()
    {
        var draft = new NodeWizardDraft { Role = "ControllerBroker" };
        var existingNodes = new[] { CreateNode("node-controller-1", "ControllerBroker") };

        var result = NodeWizardValidation.ValidateType(draft, existingNodes);

        Assert.Contains(result.Messages, message =>
            message.Severity == NodeWizardValidationSeverity.Warning
            && message.Message.Contains("odd-numbered for quorum", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateType_ObserverOnlyClusterWarnsWhenNoBrokerCapableNodeExists()
    {
        var draft = new NodeWizardDraft { Role = "Observer" };

        var result = NodeWizardValidation.ValidateType(draft, Array.Empty<NodeSummaryDto>());

        Assert.Contains(result.Messages, message =>
            message.Severity == NodeWizardValidationSeverity.Warning
            && message.Message.Contains("at least one Broker node", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateStorage_FileProviderFailsWhenParentDirectoryDoesNotExist()
    {
        var draft = new NodeWizardDraft
        {
            StorageProvider = "file",
            FileDataDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "nested", "node-data"),
        };

        var result = NodeWizardValidation.ValidateStorage(draft, Array.Empty<NodeSummaryDto>());

        Assert.Contains(result.Messages, message =>
            message.Severity == NodeWizardValidationSeverity.Error
            && message.Message.Contains("cannot be created", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateNetwork_DuplicateNodeIdFails()
    {
        var draft = new NodeWizardDraft
        {
            NodeId = "node-broker-1",
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://localhost:9091",
            ReplicationFactor = 1,
        };

        var result = NodeWizardValidation.ValidateNetwork(draft, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Messages, message =>
            message.Severity == NodeWizardValidationSeverity.Error
            && message.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateNetwork_ExistingClusterWithoutSeedsFails()
    {
        var draft = new NodeWizardDraft
        {
            NodeId = "node-broker-2",
            Url = "http://localhost:9092",
            Port = 9092,
            ReplicationFactor = 2,
        };

        var result = NodeWizardValidation.ValidateNetwork(draft, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Messages, message =>
            message.Severity == NodeWizardValidationSeverity.Error
            && message.Message.Contains("seed node is required", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateNetwork_ReplicationFactorCannotExceedTotalNodeCount()
    {
        var draft = new NodeWizardDraft
        {
            NodeId = "node-broker-2",
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://localhost:9091",
            ReplicationFactor = 3,
        };

        var result = NodeWizardValidation.ValidateNetwork(draft, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Messages, message =>
            message.Severity == NodeWizardValidationSeverity.Error
            && message.Message.Contains("cannot exceed total node count", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BuildConfigForPersistence_PreservesExistingClusterIdWhenSpecLeavesItBlank()
    {
        var existing = new BeepStreamConfigFile();
        existing.SetNormalized("cluster.id", "cluster-alpha");

        var spec = new NodeSpec
        {
            NodeId = "node-broker-1",
            Role = "Broker",
            Url = "http://localhost:9091",
            Port = 9091,
            StorageProvider = "memory",
            ClusterSeeds = Array.Empty<string>(),
            ReplicationFactor = 1,
        };

        var config = NodeConfigPersistence.BuildConfigForPersistence(
            "node-broker-1",
            spec,
            existing,
            "./beep-data",
            string.Empty);

        Assert.Equal("cluster-alpha", config.GetString("cluster.id"));
    }

    [Fact]
    public void BuildConfigForPersistence_WritesProvidedClusterId()
    {
        var spec = new NodeSpec
        {
            NodeId = "node-broker-1",
            ClusterId = "cluster-bravo",
            Role = "Broker",
            Url = "http://localhost:9091",
            Port = 9091,
            StorageProvider = "file",
            ClusterSeeds = new[] { "http://localhost:9090" },
            ReplicationFactor = 2,
        };

        var config = NodeConfigPersistence.BuildConfigForPersistence(
            "node-broker-1",
            spec,
            loadedConfig: null,
            "./beep-data",
            string.Empty);

        Assert.Equal("cluster-bravo", config.GetString("cluster.id"));
        Assert.Equal("Broker", config.GetString("node.role"));
        Assert.Equal("http://localhost:9090", config.GetString("cluster.seeds"));
    }

    private static NodeSummaryDto CreateNode(string nodeId, string role = "Broker")
        => new()
        {
            NodeId = nodeId,
            ClusterId = "cluster-alpha",
            Role = role,
            Status = "Running",
            Host = "localhost",
            Port = 9091,
            Url = "http://localhost:9091",
            StorageProvider = "file",
            ClusterSeedCount = 1,
            ReplicationFactor = 1,
            AssignedPartitionCount = 0,
        };
}