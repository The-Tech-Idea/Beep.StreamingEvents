using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileDistributedStateStoreReliabilityRegressionTest
{
    [Fact]
    public async Task ScanAsync_CorruptDocument_IsLogged_AndValidEntriesStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDistributedStateStore<string>>();
            var store = new FileDistributedStateStore<string>(root, logger: logger);

            var seeded = await store.SetAsync("orders:1", "good-state");
            await WriteStateFileAsync(root, "broken.json", "{not-json");

            var entries = new List<StateStoreEntry<string>>();
            await foreach (var entry in store.ScanAsync("orders"))
                entries.Add(entry);

            var result = Assert.Single(entries);
            Assert.Equal(seeded.Key, result.Key);
            Assert.Equal("good-state", result.Value);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("scan", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt state document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("broken.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GetAsync_InvalidPersistedValue_IsLogged_AndReturnsNull()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDistributedStateStore<string>>();
            var store = new FileDistributedStateStore<string>(root, logger: logger);

                        var seeded = await store.SetAsync("bad-state", "seed-state");
                        await WriteExistingStateFileAsync(
                                root,
                                $$"""
                                {
                                    "Key": "{{seeded.Key}}",
                                    "ValueJson": "{bad-json",
                                    "Version": 1,
                                    "UpdatedAt": "2026-04-06T00:00:00Z",
                                    "ExpiresAt": null
                                }
                                """);

            var entry = await store.GetAsync("bad-state");

            Assert.Null(entry);
            Assert.Contains(logger.Entries, logEntry =>
                logEntry.Level == LogLevel.Warning &&
                logEntry.Message.Contains("get", StringComparison.OrdinalIgnoreCase) &&
                logEntry.Message.Contains("skipped corrupt state record", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SetIfVersionAsync_CorruptExistingState_IsLogged_AndOverwritesAsInsert()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDistributedStateStore<string>>();
            var store = new FileDistributedStateStore<string>(root, logger: logger);

                        var seeded = await store.SetAsync("orders:1", "seed-state");
                        await WriteExistingStateFileAsync(
                                root,
                                $$"""
                                {
                                    "Key": "{{seeded.Key}}",
                                    "ValueJson": "{bad-json",
                                    "Version": 7,
                                    "UpdatedAt": "2026-04-06T00:00:00Z",
                                    "ExpiresAt": null
                                }
                                """);

            var entry = await store.SetIfVersionAsync("orders:1", "replacement-state", expectedVersion: 0);

            Assert.Equal(1, entry.Version);
            Assert.Equal("replacement-state", entry.Value);

            var current = await store.GetAsync("orders:1");
            Assert.NotNull(current);
            Assert.Equal("replacement-state", current!.Value);
            Assert.Contains(logger.Entries, logEntry =>
                logEntry.Level == LogLevel.Warning &&
                logEntry.Message.Contains("set if version", StringComparison.OrdinalIgnoreCase) &&
                logEntry.Message.Contains("skipped corrupt state record", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task WriteStateFileAsync(string root, string fileName, string content)
    {
        var dir = Path.Combine(root, "distributed_state");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, fileName), content);
    }

    private static async Task WriteExistingStateFileAsync(string root, string content)
    {
        var dir = Path.Combine(root, "distributed_state");
        var path = Assert.Single(Directory.GetFiles(dir, "*.json"));
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-distributed-state-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}