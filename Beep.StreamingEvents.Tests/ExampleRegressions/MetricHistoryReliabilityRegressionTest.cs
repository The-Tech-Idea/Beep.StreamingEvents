using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Telemetry;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class MetricHistoryReliabilityRegressionTest
{
    [Fact]
    public async Task StartCollectionLoop_TransientCollectorFailure_IsLogged_AndLoopRecovers()
    {
        var logger = new TestLogger<MetricHistoryStore>();
        await using var store = new MetricHistoryStore(logger);
        var attempts = 0;

        store.StartCollectionLoop(ct =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
                throw new InvalidOperationException("Injected collector failure");

            IReadOnlyList<MetricPoint> points = new[]
            {
                new MetricPoint(DateTimeOffset.UtcNow, 42, "messages.in")
            };

            return Task.FromResult(points);
        }, TimeSpan.FromMilliseconds(20));

        await WaitForConditionAsync(
            () => Task.FromResult(logger.Entries.Any(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("Metric history collection loop failed", StringComparison.OrdinalIgnoreCase))),
            TimeSpan.FromSeconds(5),
            "metric history store to log a transient collector failure");

        await WaitForConditionAsync(async () =>
        {
            var points = await store.QueryAsync(
                "messages.in",
                DateTimeOffset.UtcNow.AddMinutes(-1),
                DateTimeOffset.UtcNow.AddMinutes(1));

            return points.Count > 0;
        }, TimeSpan.FromSeconds(5), "metric history store to recover and record points");

        var recovered = await store.QueryAsync(
            "messages.in",
            DateTimeOffset.UtcNow.AddMinutes(-1),
            DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.NotEmpty(recovered);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("Metric history collection loop failed", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task WaitForConditionAsync(Func<Task<bool>> condition, TimeSpan timeout, string description)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            if (await condition().ConfigureAwait(false))
                return;

            await Task.Delay(25).ConfigureAwait(false);
        }

        throw new TimeoutException($"Timed out waiting for {description}.");
    }
}