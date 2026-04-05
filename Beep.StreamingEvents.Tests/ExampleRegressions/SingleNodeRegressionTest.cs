using System;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Testing;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

/// <summary>
/// Regression: single-node publish → consume round trip.
/// Validates the basic in-memory broker path used by all other Examples.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class SingleNodeRegressionTest : IAsyncLifetime
{
    private BeepTestKit _kit = null!;

    public async Task InitializeAsync()
    {
        _kit = BeepTestKit.Create("single-node-test");
        await Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _kit.DisposeAsync();
    }

    [Fact]
    public async Task ProduceAndConsume_SingleMessage_RoundTrips()
    {
        var payload = new OrderPlaced("ORD-001", "customer-42", 99.95m, DateTime.UtcNow);

        await _kit.ProduceAsync("orders", payload, partitionKey: "customer-42");

        var messages = await _kit.ConsumeAsync<OrderPlaced>("orders", 1, TimeSpan.FromSeconds(5));

        Assert.Single(messages);
        Assert.Equal("ORD-001",     messages[0].OrderId);
        Assert.Equal("customer-42", messages[0].CustomerId);
        Assert.Equal(99.95m,        messages[0].Total);
    }

    [Fact]
    public async Task AssertTopicCount_AfterProduce_MatchesExpected()
    {
        await _kit.ProduceAsync("count-test", new OrderPlaced("ORD-001", "c1", 1m, DateTime.UtcNow));
        await _kit.ProduceAsync("count-test", new OrderPlaced("ORD-002", "c1", 2m, DateTime.UtcNow));
        await _kit.ProduceAsync("count-test", new OrderPlaced("ORD-003", "c1", 3m, DateTime.UtcNow));

        await _kit.AssertTopicCountAsync("count-test", 3, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Produce_NoMessages_TopicCountIsZero()
    {
        // Consuming from an empty topic should return 0 messages within timeout
        var messages = await _kit.ConsumeAsync("empty-topic", 5, TimeSpan.FromMilliseconds(200));

        Assert.Empty(messages);
    }

    private record OrderPlaced(string OrderId, string CustomerId, decimal Total, DateTime PlacedAt);
}
