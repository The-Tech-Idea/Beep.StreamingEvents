using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileOffsetSeekerReliabilityRegressionTest
{
    [Fact]
    public async Task SeekAsync_CorruptBoundsDocument_IsLogged_AndOtherPartitionsContinue()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileOffsetSeeker>();
            var seeker = new FileOffsetSeeker(root, logger: logger);

            seeker.SetPartitionBounds("orders", 0, 5, 50);
            seeker.SetPartitionBounds("orders", 1, 7, 70);
            await WriteTextAsync(GetBoundsPath(root, "orders", 1), "{not-json");

            await seeker.SeekAsync(new SeekRequest(
                "orders",
                "cg-a",
                new[] { 0, 1 },
                OffsetResetTarget.Earliest,
                null,
                null));

            Assert.Equal(5, ReadCurrentOffset(GetOffsetPath(root, "orders", "cg-a", 0)));
            Assert.Equal(0, ReadCurrentOffset(GetOffsetPath(root, "orders", "cg-a", 1)));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("read minimum offset bound", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt persisted document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SeekToEndAsync_CorruptCommittedOffset_IsLogged_AndValidBoundsStillApply()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileOffsetSeeker>();
            var seeker = new FileOffsetSeeker(root, logger: logger);

            seeker.SetPartitionBounds("orders", 0, 5, 50);
            await WriteTextAsync(GetOffsetPath(root, "orders", string.Empty, 0), "{not-json");

            var results = await seeker.SeekToEndAsync("orders", new[] { 0 });

            Assert.Single(results);
            Assert.Equal(50, ReadCurrentOffset(GetOffsetPath(root, "orders", string.Empty, 0)));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("read committed offset", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt persisted document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SeekToBeginningAsync_CorruptBoundsDocument_IsLogged_AndFallsBackToZero()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileOffsetSeeker>();
            var seeker = new FileOffsetSeeker(root, logger: logger);

            seeker.SetPartitionBounds("orders", 0, 5, 50);
            await WriteTextAsync(GetBoundsPath(root, "orders", 0), "{not-json");

            await seeker.SeekToBeginningAsync("orders", new[] { 0 });

            Assert.Equal(0, ReadCurrentOffset(GetOffsetPath(root, "orders", string.Empty, 0)));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("read minimum offset bound", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt persisted document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-offset-seeker-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static async Task WriteTextAsync(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content);
    }

    private static long ReadCurrentOffset(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("CurrentOffset").GetInt64();
    }

    private static string GetOffsetPath(string root, string topic, string consumerGroup, int partition)
        => Path.Combine(root, "offsets", $"{topic}__{consumerGroup}__{partition}.json");

    private static string GetBoundsPath(string root, string topic, int partition)
        => Path.Combine(root, "offset_bounds", $"{topic}__{partition}.json");
}