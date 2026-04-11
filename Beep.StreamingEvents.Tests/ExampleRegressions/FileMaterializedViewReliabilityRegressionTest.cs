using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileMaterializedViewReliabilityRegressionTest
{
    [Fact]
    public async Task GetAllAsync_CorruptDocument_IsLogged_AndValidEntryStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileMaterializedView<string, string>>();
            var view = new FileMaterializedView<string, string>(root, logger: logger);

            await view.PutAsync("orders:1", "good-value");
            await WriteViewFileAsync(root, "default", "corrupt.json", "{not-json");

            var entries = new List<KeyValuePair<string, string>>();
            await foreach (var entry in view.GetAllAsync())
                entries.Add(entry);

            var result = Assert.Single(entries);
            Assert.Equal("orders:1", result.Key);
            Assert.Equal("good-value", result.Value);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("get all", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt view document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("corrupt.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GetAllAsync_InvalidPersistedValue_IsLogged_AndValidEntryStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileMaterializedView<string, string>>();
            var view = new FileMaterializedView<string, string>(root, logger: logger);

            await view.PutAsync("orders:1", "good-value");
            await WriteViewFileAsync(
                root,
                "default",
                "bad-record.json",
                """
                {
                  "KeyJson": "\"orders:2\"",
                  "ValueJson": "{bad-json"
                }
                """);

            var entries = new List<KeyValuePair<string, string>>();
            await foreach (var entry in view.GetAllAsync())
                entries.Add(entry);

            var result = Assert.Single(entries);
            Assert.Equal("orders:1", result.Key);
            Assert.Equal("good-value", result.Value);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("get all", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt view record", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("bad-record.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PutAsync_InvalidExistingValue_IsLogged_AndOverwritesEntry()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileMaterializedView<string, string>>();
            var view = new FileMaterializedView<string, string>(root, logger: logger);

            await view.PutAsync("orders:1", "good-value");

            var viewDir = Path.Combine(root, "materialized_view", "default");
            var persistedPath = Assert.Single(Directory.GetFiles(viewDir, "*.json"));
            await File.WriteAllTextAsync(
                persistedPath,
                """
                {
                  "KeyJson": "\"orders:1\"",
                  "ValueJson": "{bad-json"
                }
                """);

            await view.PutAsync("orders:1", "replacement-value");

            var current = await view.GetAsync("orders:1");
            Assert.Equal("replacement-value", current);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("put", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt view record", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains(Path.GetFileName(persistedPath), StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task WriteViewFileAsync(string root, string viewName, string fileName, string content)
    {
        var dir = Path.Combine(root, "materialized_view", viewName);
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, fileName), content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-materialized-view-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}