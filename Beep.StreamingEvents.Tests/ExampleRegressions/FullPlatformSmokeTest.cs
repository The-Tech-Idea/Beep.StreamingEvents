using System;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Testing;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

/// <summary>
/// Regression: full platform smoke — node starts cleanly via BeepTestKit,
/// broker is available, and basic produce/consume works end-to-end.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class FullPlatformSmokeTest : IAsyncLifetime
{
    private BeepTestKit _kit = null!;

    public async Task InitializeAsync()
    {
        _kit = BeepTestKit.Create("smoke-test");
        await Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _kit.DisposeAsync();

    [Fact]
    public async Task Node_StartsWithoutException_NodeIsAvailable()
    {
        // BeepTestKit.Create() wraps a fully initialised node; if it throws the test fails.
        Assert.NotNull(_kit.Node);
    }

    [Fact]
    public async Task MockBroker_IsAvailable_AfterCreate()
    {
        Assert.NotNull(_kit.MockBroker);
        Assert.Equal("MockBroker", _kit.MockBroker.BrokerType);
    }

    [Fact]
    public async Task ProduceConsumeOnMultipleTopics_WorksIndependently()
    {
        await _kit.ProduceAsync("topic-a", new SmokeEvent("a"));
        await _kit.ProduceAsync("topic-b", new SmokeEvent("b"));
        await _kit.ProduceAsync("topic-b", new SmokeEvent("b2"));

        await _kit.AssertTopicCountAsync("topic-a", 1, TimeSpan.FromSeconds(5));
        await _kit.AssertTopicCountAsync("topic-b", 2, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task WaitForCondition_TriggeredByProduce_CompletesWithinTimeout()
    {
        const string topic = "condition-test";
        bool received = false;

        // Produce after a small delay on a background task
        _ = Task.Run(async () =>
        {
            await Task.Delay(50);
            await _kit.ProduceAsync(topic, new SmokeEvent("trigger"));
        });

        await _kit.WaitForConditionAsync(
            async () =>
            {
                var msgs = await _kit.ConsumeAsync(topic, 1, TimeSpan.FromMilliseconds(50));
                if (msgs.Count > 0) { received = true; return true; }
                return false;
            },
            timeout: TimeSpan.FromSeconds(5),
            description: "message produced to condition-test");

        Assert.True(received);
    }

    [Fact]
    public async Task MultipleKitInstances_AreIndependent_NoSharedState()
    {
        await using var kit2 = BeepTestKit.Create("smoke-test-2");

        await _kit.ProduceAsync("isolated", new SmokeEvent("from-kit1"));
        var countKit2 = (await kit2.ConsumeAsync("isolated", 5, TimeSpan.FromMilliseconds(100))).Count;

        Assert.Equal(0, countKit2);
    }

    private record SmokeEvent(string Tag);
}
