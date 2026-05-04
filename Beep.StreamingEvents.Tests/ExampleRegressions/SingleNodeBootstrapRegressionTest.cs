using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class SingleNodeBootstrapRegressionTest
{
    [Fact]
    public async Task CreateInMemory_DefaultOptions_UsesInMemoryBrokerPath()
    {
        var node = Assert.IsType<BeepStreamingNode>(BeepStreaming.CreateInMemory("bootstrap-memory"));
        try
        {
            Assert.Equal("InMemory", node.Coordinator.Broker.BrokerType);
        }
        finally
        {
            await node.DisposeAsync();
        }
    }

    [Fact]
    public async Task CreateInMemory_WithExplicitStorageProvider_UsesStorageBackedPath()
    {
        var node = Assert.IsType<BeepStreamingNode>(BeepStreaming.CreateInMemory(new BeepStreamingOptions
        {
            InstanceId = "bootstrap-storage-via-options",
            StorageProvider = new InMemoryStorageProvider()
        }));

        try
        {
            Assert.Equal("StorageBacked", node.Coordinator.Broker.BrokerType);
        }
        finally
        {
            await node.DisposeAsync();
        }
    }

    [Fact]
    public async Task CreateWithStorage_UsesStorageBackedPath()
    {
        var node = Assert.IsType<BeepStreamingNode>(BeepStreaming.CreateWithStorage(
            new InMemoryStorageProvider(),
            new BeepStreamingOptions { InstanceId = "bootstrap-with-storage" }));

        try
        {
            Assert.Equal("StorageBacked", node.Coordinator.Broker.BrokerType);
        }
        finally
        {
            await node.DisposeAsync();
        }
    }

    [Fact]
    public async Task CreateFromConfig_WithoutStorageProvider_UsesStorageBackedFileDefaults()
    {
        var root = CreateTempDirectory();
        var previousDataDir = Environment.GetEnvironmentVariable("BEEP_DATA_DIR");
        try
        {
            var configPath = Path.Combine(root, "beep.properties");
            var dataPath = Path.Combine(root, "data");
            var config = new BeepStreamConfigFile();
            config.Set("node.id", "config-memory-node");
            await config.SaveAsync(configPath);

            Environment.SetEnvironmentVariable("BEEP_DATA_DIR", dataPath);

            var node = Assert.IsType<BeepStreamingNode>(BeepStreaming.CreateFromConfig(configPath));
            try
            {
                Assert.Equal("StorageBacked", node.Coordinator.Broker.BrokerType);
                Assert.IsType<FileCheckpointStore>(node.Coordinator.RuntimeServices.CheckpointStore);
                Assert.IsType<FileEventStore>(node.Coordinator.RuntimeServices.EventStore);
                Assert.IsType<FileOffsetSeeker>(node.Coordinator.RuntimeServices.OffsetSeeker);
            }
            finally
            {
                await node.DisposeAsync();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("BEEP_DATA_DIR", previousDataDir);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CreateFromConfig_WithFileStorageProvider_UsesStorageBackedPath()
    {
        var root = CreateTempDirectory();
        try
        {
            var configPath = Path.Combine(root, "beep.properties");
            var dataPath = Path.Combine(root, "data");
            var config = new BeepStreamConfigFile();
            config.Set("node.id", "config-file-node");
            config.Set("storage.provider", "file");
            config.Set("storage.file.data.dir", dataPath);
            await config.SaveAsync(configPath);

            var node = Assert.IsType<BeepStreamingNode>(BeepStreaming.CreateFromConfig(configPath));
            try
            {
                Assert.Equal("StorageBacked", node.Coordinator.Broker.BrokerType);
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
    public async Task CreateFromFile_UsesStorageBackedPathAndFileRuntimeDefaults()
    {
        var root = CreateTempDirectory();
        try
        {
            var dataPath = Path.Combine(root, "data");

            var node = Assert.IsType<BeepStreamingNode>(BeepStreaming.CreateFromFile(dataPath, new BeepStreamingOptions
            {
                InstanceId = "bootstrap-file-node"
            }));

            try
            {
                Assert.Equal("StorageBacked", node.Coordinator.Broker.BrokerType);
                Assert.IsType<FileCheckpointStore>(node.Coordinator.RuntimeServices.CheckpointStore);
                Assert.IsType<FileEventStore>(node.Coordinator.RuntimeServices.EventStore);
                Assert.IsType<FileDistributedLock>(node.Coordinator.RuntimeServices.DistributedLock);
                Assert.IsType<FileTenantStreamRegistry>(node.Coordinator.RuntimeServices.TenantStreamRegistry);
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

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-bootstrap-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}