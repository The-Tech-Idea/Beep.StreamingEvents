using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class ReplicationManagerReliabilityRegressionTest
{
    [Fact]
    public async Task StartAsync_IsrMonitorFailure_LogsWarning_AndContinuesWithNextLaggingFollower()
    {
        var logger = new TestLogger<ReplicationManager>();
        var metadata = new ClusterMetadataStore();
        var manager = new ReplicationManager(
            metadata,
            static (_, _, _, _, _) => Task.FromResult(true),
            new ReplicationConfig
            {
                ReplicationFactor = 2,
                MinInSyncReplicas = 1,
                DefaultAcks = AcksMode.Leader,
                ReplicaLagMaxTime = TimeSpan.FromMilliseconds(1)
            },
            "leader-1",
            logger,
            DelayBrieflyAsync);

        SeedAssignment(metadata, "leader-1", "follower-a", "topic-a");
        SeedAssignment(metadata, "leader-1", "follower-b", "topic-b");

        manager.AcknowledgeFollowerOffset("topic-a", 0, "follower-a", 0);
        manager.AcknowledgeFollowerOffset("topic-b", 0, "follower-b", 0);

        var throwFirstMetadataChange = 1;
        var successfulMetadataChanges = 0;

        metadata.MetadataChanged += (_, args) =>
        {
            if (!args.ChangeDescription.StartsWith("Partition assigned:", StringComparison.Ordinal))
                return;

            if (Interlocked.Exchange(ref throwFirstMetadataChange, 0) == 1)
                throw new InvalidOperationException("Injected ISR metadata update failure");

            Interlocked.Increment(ref successfulMetadataChanges);
        };

        try
        {
            await manager.StartAsync();

            var completed = await WaitForAsync(
                () => Volatile.Read(ref successfulMetadataChanges) >= 1 &&
                      logger.Entries.Any(entry =>
                          entry.Level == LogLevel.Warning &&
                          entry.Message.Contains("ISR monitor failed", StringComparison.OrdinalIgnoreCase)),
                TimeSpan.FromSeconds(2));

            Assert.True(completed, "Expected the ISR monitor to log the transient failure and continue shrinking a later lagging follower.");
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("ISR monitor failed", StringComparison.OrdinalIgnoreCase) &&
                entry.Exception is InvalidOperationException invalidOperationException &&
                invalidOperationException.Message.Contains("Injected ISR metadata update failure", StringComparison.Ordinal));
        }
        finally
        {
            await manager.StopAsync();
        }
    }

    private static void SeedAssignment(ClusterMetadataStore metadata, string leaderId, string followerId, string topic)
    {
        metadata.SetPartitionAssignment(new ClusterPartitionAssignment
        {
            Topic = topic,
            Partition = 0,
            LeaderNodeId = leaderId,
            ReplicaNodeIds = new[] { leaderId, followerId },
            IsrNodeIds = new[] { leaderId, followerId }
        });
    }

    private static Task DelayBrieflyAsync(TimeSpan _, CancellationToken cancellationToken)
        => Task.Delay(TimeSpan.FromMilliseconds(5), cancellationToken);

    private static async Task<bool> WaitForAsync(Func<bool> predicate, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (predicate())
                return true;

            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }

        return predicate();
    }
}