using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FilePayloadStoreReliabilityRegressionTest
{
    [Fact]
    public async Task RetrieveAsync_CorruptMetadata_IsLogged_AndReturnsNull()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FilePayloadStore>();
            var store = new FilePayloadStore(root, logger: logger);

            var entry = await store.StoreAsync(Encoding.UTF8.GetBytes("hello"), "text/plain", TimeSpan.FromMinutes(5));
            await OverwriteMetadataAsync(root, entry.ClaimId, "{not-json");

            var payload = await store.RetrieveAsync(entry.ClaimId);
            var metadata = await store.RetrieveMetadataAsync(entry.ClaimId);

            Assert.Null(payload);
            Assert.Null(metadata);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                (entry.Message.Contains("retrieve payload", StringComparison.OrdinalIgnoreCase)
                    || entry.Message.Contains("retrieve metadata", StringComparison.OrdinalIgnoreCase)) &&
                entry.Message.Contains("skipped corrupt metadata", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ExistsAsync_CorruptMetadata_IsLogged_AndReturnsFalse()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FilePayloadStore>();
            var store = new FilePayloadStore(root, logger: logger);

            var entry = await store.StoreAsync(Encoding.UTF8.GetBytes("hello"), "text/plain", TimeSpan.FromMinutes(5));
            await OverwriteMetadataAsync(
                root,
                entry.ClaimId,
                """
                {
                  "ClaimId": "broken",
                  "ContentType": "text/plain",
                  "SizeBytes": 5,
                  "Checksum": "abc",
                  "StoredAt": "not-a-date",
                  "ExpiresAt": "2026-04-06T00:05:00Z"
                }
                """);

            var exists = await store.ExistsAsync(entry.ClaimId);

            Assert.False(exists);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("check exists", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt metadata", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ListExpiredAsync_CorruptMetadata_IsLogged_AndValidExpiredEntriesStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FilePayloadStore>();
            var store = new FilePayloadStore(root, logger: logger);

            var validExpired = await store.StoreAsync(Encoding.UTF8.GetBytes("expired"), "text/plain", TimeSpan.FromMilliseconds(1));
            var validActive = await store.StoreAsync(Encoding.UTF8.GetBytes("active"), "text/plain", TimeSpan.FromMinutes(5));
            var corrupt = await store.StoreAsync(Encoding.UTF8.GetBytes("corrupt"), "text/plain", TimeSpan.FromMinutes(5));

            await Task.Delay(25);
            await OverwriteMetadataAsync(root, corrupt.ClaimId, "{not-json");

            var expired = new List<PayloadStoreEntry>();
            await foreach (var item in store.ListExpiredAsync())
                expired.Add(item);

            Assert.Contains(expired, item => item.ClaimId == validExpired.ClaimId);
            Assert.DoesNotContain(expired, item => item.ClaimId == validActive.ClaimId);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("list expired", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt metadata", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PurgeExpiredAsync_CorruptMetadata_IsLogged_AndValidExpiredEntriesStillPurge()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FilePayloadStore>();
            var store = new FilePayloadStore(root, logger: logger);

            var validExpired = await store.StoreAsync(Encoding.UTF8.GetBytes("expired"), "text/plain", TimeSpan.FromMilliseconds(1));
            var validActive = await store.StoreAsync(Encoding.UTF8.GetBytes("active"), "text/plain", TimeSpan.FromMinutes(5));
            var corrupt = await store.StoreAsync(Encoding.UTF8.GetBytes("corrupt"), "text/plain", TimeSpan.FromMinutes(5));

            await Task.Delay(25);
            await OverwriteMetadataAsync(
                root,
                corrupt.ClaimId,
                """
                {
                  "ClaimId": "corrupt",
                  "ContentType": "text/plain",
                  "SizeBytes": 7,
                  "Checksum": "abc",
                  "StoredAt": "2026-04-06T00:00:00Z",
                  "ExpiresAt": "not-a-date"
                }
                """);

            var purged = await store.PurgeExpiredAsync();

            Assert.Equal(1, purged);
            Assert.False(await store.ExistsAsync(validExpired.ClaimId));
            Assert.True(await store.ExistsAsync(validActive.ClaimId));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("purge expired", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt metadata", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task OverwriteMetadataAsync(string root, string claimId, string content)
    {
        var dir = Path.Combine(root, "payloads");
        var path = Path.Combine(dir, claimId + ".json");
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-payload-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}