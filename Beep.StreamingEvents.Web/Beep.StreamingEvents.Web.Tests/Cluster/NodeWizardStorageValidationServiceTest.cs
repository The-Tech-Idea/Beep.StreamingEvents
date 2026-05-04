using Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Cluster;

public sealed class NodeWizardStorageValidationServiceTest
{
    [Fact]
    public async Task RunChecksAsync_FileProviderWithLowDiskSpaceReportsError()
    {
        var service = new NodeWizardStorageValidationService(new StubFileStorageProbe(
            new NodeWizardFileStorageProbeResult(
                DirectoryExists: true,
                ParentExists: true,
                CanWrite: true,
                AvailableFreeBytes: 256L * 1024 * 1024)));

        var result = await service.RunChecksAsync(new NodeWizardDraft
        {
            StorageProvider = "file",
            FileDataDir = Path.Combine(Path.GetTempPath(), "beep-storage"),
        }, Array.Empty<NodeSummaryDto>());

        Assert.Contains(result.Checks, check =>
            check.Key == "storage-disk"
            && check.Severity == NodeWizardValidationSeverity.Error
            && check.Message.Contains("Minimum 1 GB required", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunChecksAsync_FileProviderWithoutWritePermissionReportsError()
    {
        var service = new NodeWizardStorageValidationService(new StubFileStorageProbe(
            new NodeWizardFileStorageProbeResult(
                DirectoryExists: true,
                ParentExists: true,
                CanWrite: false,
                AvailableFreeBytes: 5L * 1024 * 1024 * 1024,
                WriteErrorMessage: "Access denied")));

        var result = await service.RunChecksAsync(new NodeWizardDraft
        {
            StorageProvider = "file",
            FileDataDir = Path.Combine(Path.GetTempPath(), "beep-storage"),
        }, Array.Empty<NodeSummaryDto>());

        Assert.Contains(result.Checks, check =>
            check.Key == "storage-write"
            && check.Severity == NodeWizardValidationSeverity.Error
            && check.Message.Contains("Access denied", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunChecksAsync_FileProviderWithHealthyDiskAndWriteProbeReportsInfo()
    {
        var service = new NodeWizardStorageValidationService(new StubFileStorageProbe(
            new NodeWizardFileStorageProbeResult(
                DirectoryExists: true,
                ParentExists: true,
                CanWrite: true,
                AvailableFreeBytes: 5L * 1024 * 1024 * 1024)));

        var result = await service.RunChecksAsync(new NodeWizardDraft
        {
            StorageProvider = "file",
            FileDataDir = Path.Combine(Path.GetTempPath(), "beep-storage"),
        }, Array.Empty<NodeSummaryDto>());

        Assert.DoesNotContain(result.Checks, check => check.Severity == NodeWizardValidationSeverity.Error);
        Assert.Contains(result.Checks, check =>
            check.Key == "storage-write"
            && check.Severity == NodeWizardValidationSeverity.Info);
        Assert.Contains(result.Checks, check =>
            check.Key == "storage-disk"
            && check.Severity == NodeWizardValidationSeverity.Info);
    }

    [Fact]
    public async Task RunChecksAsync_MultiNodeFilePathWarnsWhenPathIsNotShared()
    {
        var service = new NodeWizardStorageValidationService(new StubFileStorageProbe(
            new NodeWizardFileStorageProbeResult(
                DirectoryExists: true,
                ParentExists: true,
                CanWrite: true,
                AvailableFreeBytes: 5L * 1024 * 1024 * 1024)));

        var result = await service.RunChecksAsync(new NodeWizardDraft
        {
            StorageProvider = "file",
            FileDataDir = Path.Combine(Path.GetTempPath(), "beep-storage"),
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "storage-shared-path"
            && check.Severity == NodeWizardValidationSeverity.Warning);
    }

    private static NodeSummaryDto CreateNode(string nodeId)
        => new()
        {
            NodeId = nodeId,
            ClusterId = "cluster-alpha",
            Role = "Broker",
            Status = "Running",
            Host = "localhost",
            Port = 9091,
            Url = "http://localhost:9091",
            StorageProvider = "file",
            ClusterSeedCount = 1,
            ReplicationFactor = 1,
            AssignedPartitionCount = 0,
        };

    private sealed class StubFileStorageProbe(NodeWizardFileStorageProbeResult result) : INodeWizardFileStorageProbe
    {
        public Task<NodeWizardFileStorageProbeResult> ProbeAsync(string fullPath, CancellationToken ct)
            => Task.FromResult(result);
    }
}