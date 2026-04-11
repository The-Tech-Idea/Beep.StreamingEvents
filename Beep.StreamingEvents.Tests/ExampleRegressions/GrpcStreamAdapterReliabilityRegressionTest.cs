using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class GrpcStreamAdapterReliabilityRegressionTest
{
    [Fact]
    public async Task PublishAsync_InvalidJsonResponse_LogsWarning_AndReturnsFailure()
    {
        var logger = new TestLogger<GrpcStreamAdapter>();
        await using var adapter = new GrpcStreamAdapter(
            new Uri("http://127.0.0.1:5020"),
            new NoOpGrpcChannelPool(),
            logger,
            static (_, _, _) => Task.FromResult(Encoding.UTF8.GetBytes("{ invalid-json")));

        var result = await adapter.PublishAsync(new BrokerPublishRequest
        {
            Topic = "demo.orders",
            EventId = "evt-1",
            PayloadBytes = Encoding.UTF8.GetBytes("payload")
        });

        Assert.False(result.Success);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("invalid PublishResponse payload", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains("Publish", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TopicExistsAsync_InvalidJsonResponse_LogsWarning_AndReturnsFalse()
    {
        var logger = new TestLogger<GrpcStreamAdapter>();
        await using var adapter = new GrpcStreamAdapter(
            new Uri("http://127.0.0.1:5021"),
            new NoOpGrpcChannelPool(),
            logger,
            static (_, _, _) => Task.FromResult(Encoding.UTF8.GetBytes("{ invalid-json")));

        var exists = await adapter.TopicExistsAsync("demo.orders");

        Assert.False(exists);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("invalid BoolResponse payload", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains("TopicExists", StringComparison.OrdinalIgnoreCase));
    }
}

sealed class NoOpGrpcChannelPool : IGrpcChannelPool
{
    public object GetOrCreateChannel(Uri address) => throw new NotSupportedException();

    public void ReleaseChannel(Uri address)
    {
    }

    public Task ShutdownAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task<bool> HealthCheckAsync(Uri address, CancellationToken ct = default) => Task.FromResult(true);
}