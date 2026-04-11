using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileDistributedLockReliabilityRegressionTest
{
    [Fact]
    public async Task TryAcquireAsync_CorruptExistingLock_IsLogged_AndOverwritten()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDistributedLock>();
            var store = new FileDistributedLock(root, logger: logger);

            var initial = await store.TryAcquireAsync("lock-1", TimeSpan.FromMinutes(5), "owner-a");
            Assert.True(initial.Acquired);

            await OverwriteSingleLockFileAsync(root, "{not-json");

            var reacquired = await store.TryAcquireAsync("lock-1", TimeSpan.FromMinutes(5), "owner-b");

            Assert.True(reacquired.Acquired);
            Assert.Equal("owner-b", await store.GetOwnerAsync("lock-1"));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("try acquire", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt lock file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RenewAsync_CorruptExistingLock_IsLogged_AndReturnsFalse()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDistributedLock>();
            var store = new FileDistributedLock(root, logger: logger);

            var acquired = await store.TryAcquireAsync("lock-2", TimeSpan.FromMinutes(5), "owner-a");
            Assert.True(acquired.Acquired);

            await OverwriteSingleLockFileAsync(
                root,
                """
                {
                  "OwnerId": "owner-a",
                  "LockToken": "bad-token",
                  "AcquiredAt": "not-a-date",
                  "ExpiresAt": "2026-04-06T00:05:00Z"
                }
                """);

            var renewed = await store.RenewAsync("lock-2", acquired.LockToken, TimeSpan.FromMinutes(5));

            Assert.False(renewed);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("renew", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt lock file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GetOwnerAsync_CorruptLock_IsLogged_AndReturnsNull()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDistributedLock>();
            var store = new FileDistributedLock(root, logger: logger);

            var acquired = await store.TryAcquireAsync("lock-3", TimeSpan.FromMinutes(5), "owner-a");
            Assert.True(acquired.Acquired);

            await OverwriteSingleLockFileAsync(
                root,
                """
                {
                  "OwnerId": "owner-a",
                  "LockToken": "token-a",
                  "AcquiredAt": "2026-04-06T00:00:00Z",
                  "ExpiresAt": "not-a-date"
                }
                """);

            var owner = await store.GetOwnerAsync("lock-3");
            var held = await store.IsHeldByAsync("lock-3", "owner-a");

            Assert.Null(owner);
            Assert.False(held);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                (entry.Message.Contains("get owner", StringComparison.OrdinalIgnoreCase)
                    || entry.Message.Contains("check owner", StringComparison.OrdinalIgnoreCase)) &&
                entry.Message.Contains("skipped corrupt lock file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task OverwriteSingleLockFileAsync(string root, string content)
    {
        var dir = Path.Combine(root, "__locks");
        var path = Assert.Single(Directory.GetFiles(dir, "*.json"));
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-lock-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}