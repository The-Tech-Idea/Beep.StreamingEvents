using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.RateLimiting;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

/// <summary>
/// Regression tests for <see cref="TokenBucketRateLimiter"/>.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class RateLimitingRegressionTest
{
    [Fact]
    public async Task TryAcquire_FirstMessage_IsAllowed()
    {
        // Arrange
        var limiter = new TokenBucketRateLimiter();
        limiter.SetConfig("client1", "orders", new RateLimitConfig
        {
            MaxMessagesPerSecond = 10,
            BurstMultiplier      = 1.0
        });

        // Act
        var result = await limiter.TryAcquireAsync("client1", "orders", messageCount: 1, byteCount: 100);

        // Assert
        Assert.True(result.Allowed);
    }

    [Fact]
    public async Task TryAcquire_ExceedsBurst_ResultIsNotAllowed()
    {
        // Arrange — allow only 1 message per second with no burst
        var limiter = new TokenBucketRateLimiter();
        limiter.SetConfig("client2", "events", new RateLimitConfig
        {
            MaxMessagesPerSecond = 1,
            BurstMultiplier      = 1.0,
            WindowSizeSeconds    = 1
        });

        // First acquisition fills the bucket
        await limiter.TryAcquireAsync("client2", "events", messageCount: 1, byteCount: 10);

        // Act — immediate second call should be denied
        var result = await limiter.TryAcquireAsync("client2", "events", messageCount: 1, byteCount: 10);

        // Assert
        Assert.False(result.Allowed);
        Assert.True(result.RetryAfter.TotalMilliseconds > 0, "RetryAfter should be positive when denied");
    }

    [Fact]
    public async Task TryAcquire_NoConfigSet_AlwaysAllows()
    {
        // Arrange — no config for this client/topic pair
        var limiter = new TokenBucketRateLimiter();

        // Act
        var result = await limiter.TryAcquireAsync("unknown-client", "unknown-topic", 100, 9999);

        // Assert — unlimited by default
        Assert.True(result.Allowed);
    }

    [Fact]
    public async Task GetConfig_AfterSetConfig_RoundTrips()
    {
        // Arrange
        var limiter = new TokenBucketRateLimiter();
        var config  = new RateLimitConfig
        {
            MaxMessagesPerSecond = 5,
            MaxBytesPerSecond    = 1024,
            BurstMultiplier      = 2.0
        };

        // Act
        limiter.SetConfig("c", "t", config);
        var retrieved = limiter.GetConfig("c", "t");

        // Assert
        Assert.NotNull(retrieved);
        Assert.Equal(5, retrieved!.MaxMessagesPerSecond);
        Assert.Equal(1024L, retrieved.MaxBytesPerSecond);
    }

    [Fact]
    public async Task RemoveConfig_ThenAcquire_AlwaysAllows()
    {
        // Arrange
        var limiter = new TokenBucketRateLimiter();
        limiter.SetConfig("c2", "t2", new RateLimitConfig { MaxMessagesPerSecond = 1 });

        // Act — exhaust, then remove config, then acquire again
        await limiter.TryAcquireAsync("c2", "t2", 1, 0);
        limiter.RemoveConfig("c2", "t2");
        var result = await limiter.TryAcquireAsync("c2", "t2", 1, 0);

        // Assert
        Assert.True(result.Allowed);
    }
}
