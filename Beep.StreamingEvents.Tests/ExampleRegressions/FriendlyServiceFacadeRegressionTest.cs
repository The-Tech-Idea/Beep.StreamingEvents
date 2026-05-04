using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Net.Http;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FriendlyServiceFacadeRegressionTest
{
    [Fact]
    public async Task RegisterAsync_InvalidTier_ReturnsValidationSummary()
    {
        var facade = new TenantLifecycleFacade(new TenantLifecycleService(new InMemoryTenantRegistry()));

        var result = await facade.RegisterAsync(new TenantRegistrationRequest("tenant-a", "Tenant A", "Gold"));

        Assert.False(result.IsSuccess);
        Assert.Equal(OperatorErrorCategory.Validation, result.ErrorCategory);
        Assert.Contains(result.ValidationIssues, issue => issue.Field == nameof(TenantRegistrationRequest.Tier));
    }

    [Fact]
    public async Task RetireAsync_MapsProgressAndReturnsRetiredTenant()
    {
        var facade = new TenantLifecycleFacade(new TenantLifecycleService(new InMemoryTenantRegistry()));
        await facade.RegisterAsync(new TenantRegistrationRequest("tenant-a", "Tenant A"));
        var progress = new CollectingProgress<OperatorProgressUpdate>();

        var result = await facade.RetireAsync(new TenantRetirementRequest("tenant-a"), progress);

        Assert.True(result.IsSuccess);
        Assert.Equal("Retired", result.Value!.Status);
        Assert.Equal(5, progress.Values.Count);
        Assert.All(progress.Values, update => Assert.Equal("tenant-retire", update.Operation));
        Assert.Equal(1, progress.Values[0].StepIndex);
        Assert.Equal(5, progress.Values[^1].StepIndex);
    }

    [Fact]
    public async Task BackupAsync_MissingOutputPath_ReturnsValidationSummary()
    {
        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();
        var facade = CreateStorageFacade();

        var result = await facade.BackupAsync(new StorageBackupRequest(storage, string.Empty));

        Assert.False(result.IsSuccess);
        Assert.Equal(OperatorErrorCategory.Validation, result.ErrorCategory);
        Assert.Contains(result.ValidationIssues, issue => issue.Field == nameof(StorageBackupRequest.OutputPath));
    }

    [Fact]
    public async Task RestoreAsync_MissingFile_ReturnsNotFound()
    {
        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();
        var facade = CreateStorageFacade();

        var result = await facade.RestoreAsync(new StorageRestoreRequest(storage, Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.beepbak.gz")));

        Assert.False(result.IsSuccess);
        Assert.Equal(OperatorErrorCategory.NotFound, result.ErrorCategory);
    }

    [Fact]
    public async Task MigrateAsync_MapsProgressAndReturnsStats()
    {
        await using var source = new InMemoryStorageProvider();
        await using var destination = new InMemoryStorageProvider();
        await source.InitializeAsync();
        await destination.InitializeAsync();
        await source.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
        await source.AppendAsync("orders", 0, new StoredMessage
        {
            Key = "1",
            Value = Encoding.UTF8.GetBytes("payload"),
            Timestamp = DateTime.UtcNow,
        });

        var facade = CreateStorageFacade();
        var progress = new CollectingProgress<OperatorProgressUpdate>();

        var result = await facade.MigrateAsync(
            new StorageMigrationRequest(source, destination, BatchSize: 1, Verify: true),
            progress);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.Verified);
        Assert.Contains(progress.Values, update => update.Operation == "storage-migration" && update.Stage == "copy");
        Assert.Contains("Migrated", result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateRuleAsync_InvalidDuration_ReturnsValidationSummary()
    {
        await using var manager = new AlertManager(new MetricsCollector());
        var facade = new AlertAdministrationFacade(manager, new System.Net.Http.HttpClient());

        var result = await facade.CreateRuleAsync(new CreateAlertRuleRequest(
            "High Lag",
            "consumer.lag",
            ">",
            100,
            "tomorrow",
            "warning"));

        Assert.False(result.IsSuccess);
        Assert.Equal(OperatorErrorCategory.Validation, result.ErrorCategory);
        Assert.Contains(result.ValidationIssues, issue => issue.Field == nameof(CreateAlertRuleRequest.Duration));
    }

    [Fact]
    public async Task RegisterWebhookChannelAsync_ValidRequest_ReturnsChannelSummary()
    {
        await using var manager = new AlertManager(new MetricsCollector());
        var facade = new AlertAdministrationFacade(manager, new System.Net.Http.HttpClient());

        var registerResult = await facade.RegisterWebhookChannelAsync(new RegisterWebhookAlertChannelRequest(
            "PagerDuty",
            "https://hooks.example.com/alerts"));
        var channelsResult = await facade.GetChannelsAsync();

        Assert.True(registerResult.IsSuccess);
        Assert.True(channelsResult.IsSuccess);

        var channel = Assert.Single(channelsResult.Value!);
        Assert.Equal("PagerDuty", channel.Name);
        Assert.Equal("Webhook", channel.ChannelType);
    }

    [Fact]
    public async Task ApplyProfileAsync_FileProvider_PersistsNormalizedRuntimeProfile()
    {
        await using var activeStorage = new InMemoryStorageProvider();
        await activeStorage.InitializeAsync();
        var facade = new NodeRuntimeProfileFacade(CreateStorageFacade(), activeStorage);
        var configPath = Path.Combine(Path.GetTempPath(), $"beep-node-{Guid.NewGuid():N}.json");
        var dataDir = Path.Combine(Path.GetTempPath(), $"beep-data-{Guid.NewGuid():N}");

        try
        {
            var result = await facade.ApplyProfileAsync(new ApplyNodeRuntimeProfileRequest(
                new NodeRuntimeProfileDefinition(
                    "node-a",
                    "Node A",
                    "worker",
                    "file",
                    dataDir,
                    true,
                    new[] { "seed-a", " seed-b " },
                    3,
                    true,
                    8080,
                    true),
                configPath));

            Assert.True(result.IsSuccess);
            Assert.True(File.Exists(configPath));
            Assert.Contains(result.Warnings, warning => warning.Contains("Restart the node", StringComparison.OrdinalIgnoreCase));
            Assert.True(result.Value!.RequiresRestart);
            Assert.Equal("file", result.Value.StorageProvider);
            Assert.Equal(dataDir, result.Value.StorageConnectionOrDataDir);
            Assert.Equal(new[] { "seed-a", "seed-b" }, result.Value.ClusterSeeds);

            var config = await BeepStreamConfigFile.LoadJsonAsync(configPath);
            Assert.Equal("file", config.GetString("storage.provider"));
            Assert.Equal(dataDir, config.GetString("storage.file.data.dir"));
            Assert.Null(config.GetString("storage.sqlite.connection.string"));
        }
        finally
        {
            if (File.Exists(configPath))
                File.Delete(configPath);
        }
    }

    [Fact]
    public async Task SwitchStorageProviderAsync_NoHot_UpdatesProviderConfig()
    {
        await using var activeStorage = new InMemoryStorageProvider();
        await activeStorage.InitializeAsync();
        var facade = new NodeRuntimeProfileFacade(CreateStorageFacade(), activeStorage);
        var configPath = Path.Combine(Path.GetTempPath(), $"beep-node-{Guid.NewGuid():N}.json");
        var dataDir = Path.Combine(Path.GetTempPath(), $"beep-store-{Guid.NewGuid():N}");

        try
        {
            var existingConfig = new BeepStreamConfigFile();
            existingConfig.SetStorageProviderConfiguration("memory");
            await existingConfig.SaveJsonAsync(configPath);

            var result = await facade.SwitchStorageProviderAsync(
                new SwitchNodeStorageProviderRequest("file", dataDir, false, configPath));

            Assert.True(result.IsSuccess);
            Assert.Equal("file", result.Value!.StorageProvider);
            Assert.Equal(dataDir, result.Value.StorageConnectionOrDataDir);
            Assert.Contains(result.Warnings, warning => warning.Contains("Restart the node", StringComparison.OrdinalIgnoreCase));

            var config = await BeepStreamConfigFile.LoadJsonAsync(configPath);
            Assert.Equal("file", config.GetString("storage.provider"));
            Assert.Equal(dataDir, config.GetString("storage.file.data.dir"));
        }
        finally
        {
            if (File.Exists(configPath))
                File.Delete(configPath);
        }
    }

    [Fact]
    public async Task SwitchStorageProviderAsync_HotFromMemoryToFile_ExportsLiveDataBeforeRestart()
    {
        await using var activeStorage = new InMemoryStorageProvider();
        await activeStorage.InitializeAsync();
        await activeStorage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
        await activeStorage.AppendAsync("orders", 0, new StoredMessage
        {
            Key = "1",
            Value = Encoding.UTF8.GetBytes("payload"),
            Timestamp = DateTime.UtcNow,
        });
        await activeStorage.CommitOffsetAsync("group-a", "orders", 0, 0);

        var facade = new NodeRuntimeProfileFacade(CreateStorageFacade(), activeStorage);
        var configPath = Path.Combine(Path.GetTempPath(), $"beep-node-{Guid.NewGuid():N}.json");
        var dataDir = Path.Combine(Path.GetTempPath(), $"beep-store-{Guid.NewGuid():N}");

        try
        {
            var result = await facade.SwitchStorageProviderAsync(
                new SwitchNodeStorageProviderRequest("file", dataDir, true, configPath));

            Assert.True(result.IsSuccess);
            Assert.Equal("file", result.Value!.StorageProvider);
            Assert.Equal(dataDir, result.Value.StorageConnectionOrDataDir);
            Assert.Contains(result.Warnings, warning => warning.Contains("Live data migration completed", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(result.Warnings, warning => warning.Contains("Restart the node", StringComparison.OrdinalIgnoreCase));

            await using var fileStorage = new FileBasedStorageProvider(dataDir);
            await fileStorage.InitializeAsync();

            var messages = await fileStorage.ReadAsync("orders", 0, 0, 10);
            Assert.Single(messages);
            Assert.Equal("1", messages[0].Key);
            Assert.Equal("payload", Encoding.UTF8.GetString(messages[0].Value));

            var committed = await fileStorage.GetCommittedOffsetAsync("group-a", "orders", 0);
            Assert.Equal(0, committed);
        }
        finally
        {
            if (File.Exists(configPath))
                File.Delete(configPath);

            if (Directory.Exists(dataDir))
                Directory.Delete(dataDir, true);
        }
    }

    [Fact]
    public async Task SetValueAsync_ClearingStorageProvider_RemovesProviderConfiguration()
    {
        await using var activeStorage = new InMemoryStorageProvider();
        await activeStorage.InitializeAsync();
        var facade = new NodeRuntimeProfileFacade(CreateStorageFacade(), activeStorage);
        var configPath = Path.Combine(Path.GetTempPath(), $"beep-node-{Guid.NewGuid():N}.json");

        try
        {
            var existingConfig = new BeepStreamConfigFile();
            existingConfig.SetStorageProviderConfiguration("file", "c:/beep-data");
            await existingConfig.SaveJsonAsync(configPath);

            var result = await facade.SetValueAsync(
                new SetNodeRuntimeConfigValueRequest("storageProvider", null, configPath));

            Assert.True(result.IsSuccess);
            Assert.Equal("memory", result.Value!.StorageProvider);

            var config = await BeepStreamConfigFile.LoadJsonAsync(configPath);
            Assert.Null(config.GetString("storage.provider"));
            Assert.Null(config.GetString("storage.file.data.dir"));
        }
        finally
        {
            if (File.Exists(configPath))
                File.Delete(configPath);
        }
    }

    [Fact]
    public async Task ApplyProfileAsync_NonUserPath_WarnsAboutCommandDefaultPath()
    {
        await using var activeStorage = new InMemoryStorageProvider();
        await activeStorage.InitializeAsync();
        var facade = new NodeRuntimeProfileFacade(CreateStorageFacade(), activeStorage);
        var configPath = Path.Combine(Path.GetTempPath(), $"beep-node-local-{Guid.NewGuid():N}.json");

        try
        {
            var result = await facade.ApplyProfileAsync(new ApplyNodeRuntimeProfileRequest(
                new NodeRuntimeProfileDefinition(
                    "node-b",
                    "Node B",
                    "worker",
                    "memory",
                    null,
                    false,
                    Array.Empty<string>(),
                    1,
                    false,
                    9090,
                    true),
                configPath));

            Assert.True(result.IsSuccess);
            Assert.Contains(
                result.Warnings,
                warning => warning.Contains(BeepStreamConfigFile.GetUserNodeConfigPath(), StringComparison.OrdinalIgnoreCase)
                           && warning.Contains("default", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (File.Exists(configPath))
                File.Delete(configPath);
        }
    }

    [Fact]
    public async Task LoadAsync_LegacyFileProviderShape_ReturnsMigrationWarning()
    {
        await using var activeStorage = new InMemoryStorageProvider();
        await activeStorage.InitializeAsync();
        var facade = new NodeRuntimeProfileFacade(CreateStorageFacade(), activeStorage);
        var configPath = Path.Combine(Path.GetTempPath(), $"beep-node-legacy-{Guid.NewGuid():N}.json");

        try
        {
            await File.WriteAllTextAsync(
                configPath,
                """
                {
                  "nodeId": "legacy-node",
                  "storageProvider": "file",
                  "storage": {
                    "file": {
                      "connectionString": "./legacy-runtime"
                    }
                  }
                }
                """);

            var result = await facade.LoadAsync(configPath);

            Assert.True(result.IsSuccess);
            Assert.Equal("legacy-node", result.Value!.NodeId);
            Assert.Equal("file", result.Value.StorageProvider);
            Assert.Equal("./legacy-runtime", result.Value.StorageConnectionOrDataDir);
            Assert.Contains(result.Warnings, warning =>
                warning.Contains("storage.file.connectionString", StringComparison.OrdinalIgnoreCase)
                && warning.Contains("storage.file.data.dir", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (File.Exists(configPath))
                File.Delete(configPath);
        }
    }

    private static StorageOperationsFacade CreateStorageFacade()
        => new(new StorageMigrationService(), new StorageBackupService(), new StorageRestoreService());
}

internal sealed class CollectingProgress<T> : IProgress<T>
{
    public List<T> Values { get; } = new();

    public void Report(T value)
        => Values.Add(value);
}
