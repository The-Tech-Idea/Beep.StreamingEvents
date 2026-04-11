using System;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class GrpcChannelPoolReliabilityRegressionTest
{
    [Fact]
    public async Task HealthCheckAsync_ConnectFailure_LogsWarning_AndReturnsFalse()
    {
        var logger = new TestLogger<DefaultGrpcChannelPool>();
        await using var pool = new DefaultGrpcChannelPool(
            new DefaultGrpcStreamConfig(),
            logger: logger,
            connectInvoker: static (_, _) => throw new InvalidOperationException("Injected connect failure"));

        var address = new Uri("http://127.0.0.1:1");

        var healthy = await pool.HealthCheckAsync(address);

        Assert.False(healthy);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("gRPC channel health check failed", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains(address.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ShutdownAsync_ShutdownFailure_LogsWarning_AndClearsPool()
    {
        var logger = new TestLogger<DefaultGrpcChannelPool>();
        await using var pool = new DefaultGrpcChannelPool(
            new DefaultGrpcStreamConfig(),
            logger: logger,
            shutdownInvoker: static (_, _) => throw new InvalidOperationException("Injected shutdown failure"));

        var address = new Uri("http://127.0.0.1:5001");
        var firstChannel = pool.GetOrCreateChannel(address);

        await pool.ShutdownAsync(CancellationToken.None);

        var secondChannel = pool.GetOrCreateChannel(address);

        Assert.NotSame(firstChannel, secondChannel);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("gRPC channel shutdown failed", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains(address.ToString(), StringComparison.OrdinalIgnoreCase));
    }
}