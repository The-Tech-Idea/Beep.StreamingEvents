using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Config;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class PlaygroundReliabilityRegressionTest
{
    [Fact]
    public async Task StartAsync_AutoShutdownDisposeFailure_IsLogged_AndFollowUpDisposeDoesNotThrow()
    {
        var logger = new TestLogger<PlaygroundMode>();
        var node = new ThrowingDisposeNode();
        var broker = new NoOpBrokerAdapter();
        await using var playground = new PlaygroundMode(_ => node, _ => broker, logger);

        await playground.StartAsync(new PlaygroundOptions
        {
            InstanceId = "playground-test",
            DemoTopics = new[] { "demo.orders" },
            SeedSampleData = false,
            AutoShutdownAfter = TimeSpan.FromMilliseconds(20)
        });

        await WaitForConditionAsync(
            () => Task.FromResult(logger.Entries.Exists(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("Playground auto-shutdown failed", StringComparison.OrdinalIgnoreCase))),
            TimeSpan.FromSeconds(5),
            "playground to log an auto-shutdown failure");

        Assert.Equal(1, node.DisposeCalls);

        await playground.DisposeAsync();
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

sealed class ThrowingDisposeNode : IBeepStreamNode
{
    public int DisposeCalls { get; private set; }

    public string NodeId => "playground-node";
    public NodeStatus Status => NodeStatus.Running;
    public NodeRole Role => NodeRole.Broker;
    public BeepStreamNodeConfig Config => new();
    public IReadOnlyDictionary<string, IReadOnlyList<int>> AssignedPartitions { get; } = new Dictionary<string, IReadOnlyList<int>>();

    public event EventHandler<NodeStatusChangedEventArgs>? StatusChanged
    {
        add { }
        remove { }
    }

    public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public NodeHealthSnapshot GetHealth() => new() { NodeId = NodeId, Status = Status };

    public ValueTask DisposeAsync()
    {
        DisposeCalls++;
        throw new InvalidOperationException("Injected node dispose failure");
    }
}

sealed class NoOpBrokerAdapter : IBrokerAdapter
{
    public string BrokerType => "Test";

    public Task<PublishResult> PublishAsync(BrokerPublishRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(PublishResult.Ok(request.EventId ?? Guid.NewGuid().ToString("N")));

    public Task<IReadOnlyList<PublishResult>> PublishBatchAsync(IEnumerable<BrokerPublishRequest> requests, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<PublishResult>>(Array.Empty<PublishResult>());

    public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(BrokerSubscribeRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        yield break;
    }

    public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}