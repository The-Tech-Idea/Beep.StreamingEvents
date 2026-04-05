using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Testing;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

/// <summary>
/// Regression tests for the multi-tenant isolation stack:
/// <see cref="TenantAwareBrokerAdapter"/>, <see cref="InMemoryTenantRegistry"/>,
/// and <see cref="PrefixTenantTopicResolver"/>.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class TenantIsolationRegressionTest : IAsyncLifetime
{
    private BeepTestKit _kit = null!;

    public async Task InitializeAsync()
    {
        _kit = BeepTestKit.Create("tenant-regression");
        await Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _kit.DisposeAsync();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static BrokerPublishRequest BuildRequest(string topic, string tenantId)
    {
        var headers = new Dictionary<string, string>
        {
            [StreamHeaderNames.TenantId] = tenantId
        };
        return new BrokerPublishRequest
        {
            Topic        = topic,
            EventId      = Guid.NewGuid().ToString(),
            PayloadBytes = Encoding.UTF8.GetBytes("{}"),
            ContentType  = "application/json",
            Headers      = headers
        };
    }

    // ── Facts ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task PrefixResolver_Resolve_ReturnsPrefixedTopic()
    {
        // Act
        var resolver  = new PrefixTenantTopicResolver();
        var physical  = resolver.Resolve("acme", "orders");

        // Assert
        Assert.Equal("acme.orders", physical);
    }

    [Fact]
    public async Task Publish_SuspendedTenant_ThrowsTenantSuspendedException()
    {
        // Arrange
        var registry = new InMemoryTenantRegistry();
        await registry.RegisterAsync(new TenantStreamContext
        {
            TenantId   = "tenant1",
            TenantName = "Tenant One"
        });
        await registry.SuspendAsync("tenant1", "test-suspension");

        var adapter = new TenantAwareBrokerAdapter(
            inner:    _kit.MockBroker,
            resolver: new PrefixTenantTopicResolver(),
            registry: registry);

        var request = BuildRequest("orders", "tenant1");

        // Act + Assert
        await Assert.ThrowsAsync<TenantSuspendedException>(async () =>
            await adapter.PublishAsync(request));
    }

    [Fact]
    public async Task Publish_ActiveTenant_RoutesToPhysicalTopic()
    {
        // Arrange
        const string tenantId     = "acme";
        const string logicalTopic = "orders";
        var expected              = $"{tenantId}.{logicalTopic}";

        var registry = new InMemoryTenantRegistry();
        await registry.RegisterAsync(new TenantStreamContext
        {
            TenantId = tenantId
        });

        var adapter = new TenantAwareBrokerAdapter(
            inner:    _kit.MockBroker,
            resolver: new PrefixTenantTopicResolver(),
            registry: registry);

        var request = BuildRequest(logicalTopic, tenantId);

        // Act
        await adapter.PublishAsync(request);

        // Assert — MockBroker received the message on the physical (prefixed) topic
        Assert.Equal(1, _kit.MockBroker.PublishCount(expected));
    }

    [Fact]
    public async Task Publish_UnregisteredTenantWithNoHeader_PassesThroughUnchanged()
    {
        // Arrange — request without x-tenant-id header, adapter should forward unchanged
        var registry = new InMemoryTenantRegistry();
        var adapter  = new TenantAwareBrokerAdapter(
            inner:    _kit.MockBroker,
            resolver: new PrefixTenantTopicResolver(),
            registry: registry);

        var request = new BrokerPublishRequest
        {
            Topic        = "raw-topic",
            EventId      = Guid.NewGuid().ToString(),
            PayloadBytes = Encoding.UTF8.GetBytes("{}"),
            ContentType  = "application/json",
            Headers      = new Dictionary<string, string>()  // no tenant header
        };

        // Act
        await adapter.PublishAsync(request);

        // Assert — routed verbatim to "raw-topic"
        Assert.Equal(1, _kit.MockBroker.PublishCount("raw-topic"));
    }
}
