using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

// ─────────────────────────────────────────────────────────────────────────────
//  Spy interceptor — records which Order values have been invoked
// ─────────────────────────────────────────────────────────────────────────────

file sealed class OrderCapturingInterceptor : IProducerInterceptor
{
    private readonly List<int> _log;

    public OrderCapturingInterceptor(int order, List<int> log)
    {
        Order = order;
        _log  = log;
    }

    public int Order { get; }

    public Task OnBeforePublishAsync(IStreamInterceptorContext ctx, CancellationToken ct)
    {
        _log.Add(Order);
        return Task.CompletedTask;
    }

    public Task OnAfterPublishAsync(IStreamInterceptorContext ctx, PublishResult result, CancellationToken ct)
        => Task.CompletedTask;
}

// ─────────────────────────────────────────────────────────────────────────────
//  Minimal IStreamInterceptorContext stub
// ─────────────────────────────────────────────────────────────────────────────

file sealed class StubInterceptorContext : IStreamInterceptorContext
{
    private readonly Dictionary<string, object> _metadata = new();

    public IDictionary<string, string> Headers { get; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, object> Metadata => _metadata;
    public string? TraceId { get; init; }

    public void SetMetadata(string key, object value) => _metadata[key] = value;
}

// ─────────────────────────────────────────────────────────────────────────────
//  InterceptorOrderRegressionTest
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Regression tests for <see cref="StreamPipelineBuilder"/> interceptor ordering.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class InterceptorOrderRegressionTest
{
    [Fact]
    public async Task Build_SortsInterceptors_AscendingOrder()
    {
        // Arrange
        var log = new List<int>();
        var builder = new StreamPipelineBuilder()
            .UseProducerInterceptor(new OrderCapturingInterceptor(100,  log))
            .UseProducerInterceptor(new OrderCapturingInterceptor(-100, log))
            .UseProducerInterceptor(new OrderCapturingInterceptor(0,    log));

        var (producerChain, _) = builder.Build();

        // Act
        await producerChain.RunBeforePublishAsync(new StubInterceptorContext(), CancellationToken.None);

        // Assert — executed in ascending order
        Assert.Equal(new[] { -100, 0, 100 }, log);
    }

    [Fact]
    public async Task Build_AllRunEvenWithSameOrder()
    {
        // Arrange — two interceptors at the same Order value
        var log     = new List<int>();
        var builder = new StreamPipelineBuilder()
            .UseProducerInterceptor(new OrderCapturingInterceptor(50, log))
            .UseProducerInterceptor(new OrderCapturingInterceptor(50, log));

        var (chain, _) = builder.Build();

        // Act
        await chain.RunBeforePublishAsync(new StubInterceptorContext(), CancellationToken.None);

        // Assert — both executed
        Assert.Equal(2, log.Count);
        Assert.All(log, v => Assert.Equal(50, v));
    }

    [Fact]
    public async Task EmptyPipeline_DoesNotThrow()
    {
        // Arrange
        var (chain, _) = new StreamPipelineBuilder().Build();

        // Act + Assert — no interceptors, no error
        await chain.RunBeforePublishAsync(new StubInterceptorContext(), CancellationToken.None);
    }

    [Fact]
    public async Task Build_CanBeCalledMultipleTimes_EachProducesIndependentChain()
    {
        // Arrange
        var log1 = new List<int>();
        var log2 = new List<int>();

        var builder = new StreamPipelineBuilder()
            .UseProducerInterceptor(new OrderCapturingInterceptor(10, log1))
            .UseProducerInterceptor(new OrderCapturingInterceptor(10, log2));

        // Act — build twice and run both chains
        var (c1, _) = builder.Build();
        var (c2, _) = builder.Build();

        await c1.RunBeforePublishAsync(new StubInterceptorContext(), CancellationToken.None);
        await c2.RunBeforePublishAsync(new StubInterceptorContext(), CancellationToken.None);

        // Assert — each chain ran its own snapshot, so two builds execute four interceptor invocations total.
        Assert.Equal(4, log1.Count + log2.Count);
    }
}
