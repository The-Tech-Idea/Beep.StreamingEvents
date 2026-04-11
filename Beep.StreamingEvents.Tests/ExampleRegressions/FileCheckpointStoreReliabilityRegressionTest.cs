using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileCheckpointStoreReliabilityRegressionTest
{
    [Fact]
    public async Task ListAsync_CorruptCheckpointDocument_IsLogged_AndValidEntriesStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileCheckpointStore>();
            var store = new FileCheckpointStore(root, logger);

            await store.CommitAsync(new CheckpointRecord
            {
                Topic = "orders",
                PartitionKey = "0",
                ConsumerGroup = "group-a",
                OffsetToken = "off-1",
                SequenceNumber = 10,
                EventId = "evt-1",
                CommittedAt = DateTimeOffset.UtcNow
            });

            await WriteCheckpointFileAsync(root, "broken.json", "{not-json");

            var checkpoints = await store.ListAsync("group-a");

            var checkpoint = Assert.Single(checkpoints);
            Assert.Equal("orders", checkpoint.Topic);
            Assert.Equal("group-a", checkpoint.ConsumerGroup);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("list", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt checkpoint document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("broken.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PruneAsync_CorruptCheckpointDocument_IsLogged_AndValidExpiredEntriesStillPruned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileCheckpointStore>();
            var store = new FileCheckpointStore(root, logger);

            await store.CommitAsync(new CheckpointRecord
            {
                Topic = "orders",
                PartitionKey = "0",
                ConsumerGroup = "group-a",
                OffsetToken = "off-1",
                SequenceNumber = 10,
                EventId = "evt-1",
                CommittedAt = DateTimeOffset.UtcNow.AddDays(-2)
            });

            await WriteCheckpointFileAsync(root, "broken.json", "{not-json");

            await store.PruneAsync(DateTime.UtcNow.AddDays(-1));

            var checkpoints = await store.ListAsync("group-a");

            Assert.Empty(checkpoints);
            Assert.True(File.Exists(Path.Combine(root, "checkpoints", "broken.json")));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("prune", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt checkpoint document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("broken.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task WriteCheckpointFileAsync(string root, string fileName, string content)
    {
        var dir = Path.Combine(root, "checkpoints");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, fileName), content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-checkpoint-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}