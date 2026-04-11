using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class ConsumerGroupCoordinatorReliabilityRegressionTest
{
    [Fact]
    public async Task StartAsync_HeartbeatMonitorFailure_LogsWarning_AndRecovers()
    {
        var metadata = new ClusterMetadataStore();
        metadata.RegisterTopic("topic-a", 1, 1);

        var logger = new TestLogger<ConsumerGroupCoordinator>();
        var throwOnce = 1;
        var coordinator = new ConsumerGroupCoordinator(
            metadata,
            new GroupRebalanceProtocol(),
            "node-1",
            logger: logger,
            delayAsync: DelayBrieflyAsync,
            beforeGroupHeartbeatSweep: _ =>
            {
                if (Interlocked.Exchange(ref throwOnce, 0) == 1)
                    throw new InvalidOperationException("Injected group heartbeat sweep failure");
            });

        await coordinator.JoinGroupAsync("group-a", "consumer-1", new[] { "topic-a" });

        try
        {
            await coordinator.StartAsync(new BeepStreamClusterConfig
            {
                ConsumerHeartbeatInterval = TimeSpan.FromMilliseconds(5),
                SessionTimeout = TimeSpan.Zero
            });

            var completed = await WaitForAsync(
                () => coordinator.GetGroupState("group-a")?.Status == GroupStatus.Empty &&
                      logger.Entries.Any(entry =>
                          entry.Level == LogLevel.Warning &&
                          entry.Message.Contains("heartbeat monitor failed", StringComparison.OrdinalIgnoreCase)),
                TimeSpan.FromSeconds(2));

            Assert.True(completed, "Expected the heartbeat monitor to log the transient failure and remove the expired member on a later retry.");
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("heartbeat monitor failed", StringComparison.OrdinalIgnoreCase) &&
                entry.Exception is InvalidOperationException invalidOperationException &&
                invalidOperationException.Message.Contains("Injected group heartbeat sweep failure", StringComparison.Ordinal));
            Assert.Equal(GroupStatus.Empty, coordinator.GetGroupState("group-a")?.Status);
        }
        finally
        {
            await coordinator.StopAsync();
        }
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