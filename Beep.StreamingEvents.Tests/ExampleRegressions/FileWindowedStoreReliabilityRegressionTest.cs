using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileWindowedStoreReliabilityRegressionTest
{
    [Fact]
    public async Task FetchRangeAsync_CorruptDocument_IsLogged_AndValidWindowStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileWindowedStore<string, string>>();
            var store = new FileWindowedStore<string, string>(root, logger);
            var windowKey = new WindowedKey<string>("orders", DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(-4));

            await store.PutAsync(windowKey, "good-window");
            await WriteWindowFileAsync(root, "broken.json", "{not-json");

            var windows = new List<WindowedEntry<string, string>>();
            await foreach (var entry in store.FetchRangeAsync("orders", DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow))
                windows.Add(entry);

            var result = Assert.Single(windows);
            Assert.Equal("good-window", result.Value);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("fetch range", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt window document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("broken.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FetchRangeAsync_InvalidWindowValue_IsLogged_AndValidWindowStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileWindowedStore<string, string>>();
            var store = new FileWindowedStore<string, string>(root, logger);
            var now = DateTimeOffset.UtcNow;

            await store.PutAsync(new WindowedKey<string>("orders", now.AddMinutes(-5), now.AddMinutes(-4)), "good-window");
            await WriteWindowFileAsync(
                root,
                "bad-record.json",
                $$"""
                {
                  "KeyJson": "\"orders\"",
                  "WindowStart": "{{now.AddMinutes(-3):O}}",
                  "WindowEnd": "{{now.AddMinutes(-2):O}}",
                  "ValueJson": "{bad-json",
                  "EventCount": 1,
                  "LastUpdated": "{{now:O}}"
                }
                """);

            var windows = new List<WindowedEntry<string, string>>();
            await foreach (var entry in store.FetchRangeAsync("orders", now.AddHours(-1), now))
                windows.Add(entry);

            var result = Assert.Single(windows);
            Assert.Equal("good-window", result.Value);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("fetch range", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt window record", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("bad-record.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ExpireOldWindowsAsync_CorruptWindowMetadata_IsLogged_AndValidOldWindowStillExpires()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileWindowedStore<string, string>>();
            var store = new FileWindowedStore<string, string>(root, logger);
            var now = DateTimeOffset.UtcNow;

            await store.PutAsync(new WindowedKey<string>("orders", now.AddDays(-3), now.AddDays(-3).AddMinutes(1)), "stale-window");
            await WriteWindowFileAsync(
                root,
                "bad-metadata.json",
                $$"""
                {
                  "KeyJson": "\"orders\"",
                  "WindowStart": "not-a-date",
                  "WindowEnd": "{{now:O}}",
                  "ValueJson": "\"payload\"",
                  "EventCount": 1,
                  "LastUpdated": "{{now:O}}"
                }
                """);

            var expired = await store.ExpireOldWindowsAsync(now.AddDays(-1));

            Assert.Equal(1, expired);
            Assert.True(File.Exists(Path.Combine(root, "windowed_store", "bad-metadata.json")));
            Assert.Equal(1, await store.CountAsync());
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("expire old windows", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt window record", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("bad-metadata.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task WriteWindowFileAsync(string root, string fileName, string content)
    {
        var dir = Path.Combine(root, "windowed_store");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, fileName), content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-windowed-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}