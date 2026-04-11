using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileSnapshotStoreReliabilityRegressionTest
{
    [Fact]
    public async Task TryLoadLatestAsync_CorruptLatestSnapshotRecord_IsLogged_AndFallsBackToPreviousVersion()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileSnapshotStore<string>>();
            var store = new FileSnapshotStore<string>(root, logger);

            await store.SaveSnapshotAsync(new SnapshotRecord<string>
            {
                SnapshotId = "snap-1",
                StreamId = "stream-1",
                AtVersion = 1,
                State = "good-state",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-1)
            });

            await WriteSnapshotFileAsync(
                root,
                "stream-1",
                "snap-2",
                """
                {
                  "SnapshotId": "snap-2",
                  "StreamId": "stream-1",
                  "AtVersion": 2,
                  "StateJson": "{bad-json",
                  "CreatedAt": "2026-04-06T00:00:00.0000000+00:00"
                }
                """);

            var latest = await store.TryLoadLatestAsync("stream-1");

            Assert.NotNull(latest);
            Assert.Equal(1, latest!.AtVersion);
            Assert.Equal("good-state", latest.State);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped corrupt snapshot record", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("snap-2.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ListSnapshotsAsync_CorruptSnapshotDocument_IsLogged_AndValidSnapshotsStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileSnapshotStore<string>>();
            var store = new FileSnapshotStore<string>(root, logger);

            await store.SaveSnapshotAsync(new SnapshotRecord<string>
            {
                SnapshotId = "snap-1",
                StreamId = "stream-1",
                AtVersion = 1,
                State = "good-state",
                CreatedAt = DateTimeOffset.UtcNow
            });

            await WriteSnapshotFileAsync(root, "stream-1", "broken", "{not-json");

            var snapshots = await store.ListSnapshotsAsync("stream-1");

            var snapshot = Assert.Single(snapshots);
            Assert.Equal("snap-1", snapshot.SnapshotId);
            Assert.Equal("good-state", snapshot.State);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped corrupt snapshot document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("broken.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task WriteSnapshotFileAsync(string root, string streamId, string snapshotId, string content)
    {
        var streamDir = Path.Combine(root, "snapshots", streamId);
        Directory.CreateDirectory(streamDir);
        var path = Path.Combine(streamDir, $"{snapshotId}.json");
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-snapshot-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}