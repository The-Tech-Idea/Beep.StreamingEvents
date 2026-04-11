using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileIdempotencyStoreReliabilityRegressionTest
{
    [Fact]
    public async Task TryClaimAsync_CorruptExistingClaim_IsLogged_AndOverwritten()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileIdempotencyStore>();
            var store = new FileIdempotencyStore(root, logger: logger);

            Assert.True(await store.TryClaimAsync("evt-1", TimeSpan.FromMinutes(5)));
            await OverwriteSingleClaimFileAsync(root, "{not-json");

            var claimed = await store.TryClaimAsync("evt-1", TimeSpan.FromMinutes(5));

            Assert.True(claimed);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("try claim", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt claim", StringComparison.OrdinalIgnoreCase));
            Assert.True(await store.IsSeenAsync("evt-1"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task IsSeenAsync_CorruptClaim_IsLogged_AndReturnsFalse()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileIdempotencyStore>();
            var store = new FileIdempotencyStore(root, logger: logger);

            Assert.True(await store.TryClaimAsync("evt-2", TimeSpan.FromMinutes(5)));
            await OverwriteSingleClaimFileAsync(
                root,
                """
                {
                  "IdempotencyKey": "evt-2",
                  "ClaimedAt": "2026-04-06T00:00:00Z",
                  "ExpiresAt": "not-a-date",
                  "Status": "Claimed"
                }
                """);

            var seen = await store.IsSeenAsync("evt-2");

            Assert.False(seen);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("is seen", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt claim", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task OverwriteSingleClaimFileAsync(string root, string content)
    {
        var dir = Path.Combine(root, "idempotency");
        var path = Assert.Single(Directory.GetFiles(dir, "*.json"));
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-idempotency-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}