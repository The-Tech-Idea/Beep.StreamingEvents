using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileLeaderElectionReliabilityRegressionTest
{
    [Fact]
    public async Task TryBecomeLeaderAsync_CorruptExistingLease_IsLogged_AndOverwritten()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileLeaderElection>();
            var election = new FileLeaderElection(root, logger: logger);

            Assert.True(await election.TryBecomeLeaderAsync("resource-1", "node-a", TimeSpan.FromMinutes(5)));
            await OverwriteSingleLeaseFileAsync(root, "{not-json");

            var becameLeader = await election.TryBecomeLeaderAsync("resource-1", "node-b", TimeSpan.FromMinutes(5));

            Assert.True(becameLeader);
            Assert.Equal("node-b", await election.GetCurrentLeaderAsync("resource-1"));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("try become leader", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt lease file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RenewLeadershipAsync_CorruptExistingLease_IsLogged_AndReturnsFalse()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileLeaderElection>();
            var election = new FileLeaderElection(root, logger: logger);

            Assert.True(await election.TryBecomeLeaderAsync("resource-2", "node-a", TimeSpan.FromMinutes(5)));
            await OverwriteSingleLeaseFileAsync(
                root,
                """
                {
                  "InstanceId": "node-a",
                  "LockToken": "token-a",
                  "AcquiredAt": "not-a-date",
                  "ExpiresAt": "2026-04-06T00:05:00Z"
                }
                """);

            var renewed = await election.RenewLeadershipAsync("resource-2", "node-a", TimeSpan.FromMinutes(5));

            Assert.False(renewed);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("renew leadership", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt lease file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GetCurrentLeaderAsync_CorruptLease_IsLogged_AndReturnsNull()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileLeaderElection>();
            var election = new FileLeaderElection(root, logger: logger);

            Assert.True(await election.TryBecomeLeaderAsync("resource-3", "node-a", TimeSpan.FromMinutes(5)));
            await OverwriteSingleLeaseFileAsync(
                root,
                """
                {
                  "InstanceId": "node-a",
                  "LockToken": "token-a",
                  "AcquiredAt": "2026-04-06T00:00:00Z",
                  "ExpiresAt": "not-a-date"
                }
                """);

            var leader = await election.GetCurrentLeaderAsync("resource-3");
            var isLeader = await election.IsLeaderAsync("resource-3", "node-a");

            Assert.Null(leader);
            Assert.False(isLeader);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("get current leader", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt lease file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task TryBecomeLeaderAsync_WaitsForPerResourceLock_BeforeWritingLease()
    {
        var root = CreateTempDirectory();
        try
        {
            var election = new FileLeaderElection(root);
            var leaderDir = Path.Combine(root, "__leader");
            Directory.CreateDirectory(leaderDir);

            var lockPath = Path.Combine(leaderDir, "resource-4.lck");
            var heldLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                var becomeLeaderTask = election.TryBecomeLeaderAsync("resource-4", "node-a", TimeSpan.FromMinutes(5));

                await Task.Delay(100);
                Assert.False(becomeLeaderTask.IsCompleted);

                heldLock.Dispose();

                Assert.True(await becomeLeaderTask);
                Assert.Equal("node-a", await election.GetCurrentLeaderAsync("resource-4"));
            }
            finally
            {
                heldLock.Dispose();
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task OverwriteSingleLeaseFileAsync(string root, string content)
    {
        var dir = Path.Combine(root, "__leader");
        var path = Assert.Single(Directory.GetFiles(dir, "*.json"));
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-leader-election-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}