using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class GrpcStreamHealthProbeReliabilityRegressionTest
{
    [Fact]
    public async Task CheckAsync_ChannelPoolThrows_LogsWarning_AndReturnsUnhealthyReport()
    {
        var address = new Uri("http://127.0.0.1:5010");
        var logger = new TestLogger<GrpcStreamHealthProbe>();
        var probe = new GrpcStreamHealthProbe(new ThrowingGrpcChannelPool(), address, logger);

        var report = await probe.CheckAsync("demo.orders", "demo-group");

        Assert.Equal(StreamHealthStatus.Unhealthy, report.Status);
        Assert.Contains(report.Issues, issue => issue.Contains(address.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("gRPC stream health probe failed", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains(address.ToString(), StringComparison.OrdinalIgnoreCase));
    }
}

sealed class ThrowingGrpcChannelPool : IGrpcChannelPool
{
    public object GetOrCreateChannel(Uri address) => new object();

    public void ReleaseChannel(Uri address)
    {
    }

    public Task ShutdownAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task<bool> HealthCheckAsync(Uri address, CancellationToken ct = default)
        => Task.FromException<bool>(new InvalidOperationException("Injected pool failure"));
}