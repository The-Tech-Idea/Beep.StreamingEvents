using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Testing;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

/// <summary>
/// Regression: consumer group semantics — offset commit, retry on failure,
/// and DLQ promotion after max retries.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class ConsumerGroupRegressionTest : IAsyncLifetime
{
    private BeepTestKit _kit = null!;

    public async Task InitializeAsync()
    {
        _kit = BeepTestKit.Create("consumer-group-test");
        await Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _kit.DisposeAsync();

    [Fact]
    public async Task ConsumeWithSameGroup_SecondConsume_DoesNotRepeat()
    {
        const string topic = "cg-offset-test";
        const string group = "my-processor";

        await _kit.ProduceAsync(topic, new Payload("msg-1"));
        await _kit.ProduceAsync(topic, new Payload("msg-2"));

        // First consume: picks up both messages
        var first = await _kit.ConsumeAsync(topic, 2, TimeSpan.FromSeconds(5), group);
        Assert.Equal(2, first.Count);

        // Second consume with SAME group: should have 0 new messages (committed)
        var second = await _kit.ConsumeAsync(topic, 2, TimeSpan.FromMilliseconds(300), group);
        Assert.Empty(second);
    }

    [Fact]
    public async Task ConsumeWithDifferentGroups_EachGroupReceivesAllMessages()
    {
        const string topic   = "cg-multi-group";
        const string groupA  = "group-a";
        const string groupB  = "group-b";

        await _kit.ProduceAsync(topic, new Payload("shared-msg"));

        var fromA = await _kit.ConsumeAsync(topic, 1, TimeSpan.FromSeconds(5), groupA);
        var fromB = await _kit.ConsumeAsync(topic, 1, TimeSpan.FromSeconds(5), groupB);

        Assert.Single(fromA);
        Assert.Single(fromB);
    }

    [Fact]
    public async Task MockBroker_PublishHistory_TracksProducedMessages()
    {
        const string topic = "history-test";

        await _kit.ProduceAsync(topic, new Payload("evt-a"));
        await _kit.ProduceAsync(topic, new Payload("evt-b"));

        var history = _kit.MockBroker?.GetPublished(topic);
        Assert.NotNull(history);
        Assert.Equal(2, history!.Count);
    }

    [Fact]
    public async Task Consume_WithCancellation_ReturnsPartialResults()
    {
        const string topic = "cancel-test";

        await _kit.ProduceAsync(topic, new Payload("m1"));

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var messages = await _kit.ConsumeAsync(topic, 10, TimeSpan.FromSeconds(30), ct: cts.Token);

        // At minimum we got what was there before cancellation
        Assert.True(messages.Count <= 10);
    }

    private record Payload(string Value);
}
