using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.GeoReplication;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

/// <summary>
/// Regression tests for <see cref="InMemoryReplicationOffsetStore"/>.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class GeoReplicationRegressionTest
{
    private readonly InMemoryReplicationOffsetStore _store = new();

    [Fact]
    public async Task SaveAndGetOffset_RoundTrips()
    {
        // Act
        await _store.SaveOffsetAsync("policy1", "my-topic", partition: 0, offset: 42L);
        var result = await _store.GetOffsetAsync("policy1", "my-topic", partition: 0);

        // Assert
        Assert.Equal(42L, result);
    }

    [Fact]
    public async Task GetOffset_NonExistent_ReturnsNull()
    {
        // Act
        var result = await _store.GetOffsetAsync("does-not-exist", "no-topic", partition: 3);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task SaveOffset_Overwrite_ReturnsLatest()
    {
        // Arrange
        await _store.SaveOffsetAsync("policy1", "events", partition: 0, offset: 10L);

        // Act — overwrite with newer offset
        await _store.SaveOffsetAsync("policy1", "events", partition: 0, offset: 99L);
        var result = await _store.GetOffsetAsync("policy1", "events", partition: 0);

        // Assert
        Assert.Equal(99L, result);
    }

    [Fact]
    public async Task DifferentPartitions_StoredIndependently()
    {
        // Arrange
        await _store.SaveOffsetAsync("p1", "topic", partition: 0, offset: 100L);
        await _store.SaveOffsetAsync("p1", "topic", partition: 1, offset: 200L);

        // Act
        var p0 = await _store.GetOffsetAsync("p1", "topic", partition: 0);
        var p1 = await _store.GetOffsetAsync("p1", "topic", partition: 1);

        // Assert
        Assert.Equal(100L, p0);
        Assert.Equal(200L, p1);
    }
}
