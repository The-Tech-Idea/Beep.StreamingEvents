using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class ReactiveStreamBridgeReliabilityRegressionTest
{
    [Fact]
    public async Task AsAsyncEnumerable_SynchronousObservableBeyondBuffer_PreservesAllItems()
    {
        var source = new SynchronousRangeObservable(400);

        var items = new List<int>();
        await foreach (var item in source.AsAsyncEnumerable())
            items.Add(item);

        Assert.Equal(400, items.Count);
        Assert.Equal(Enumerable.Range(0, 400), items);
    }

    [Fact]
    public async Task AsChannelReader_SynchronousObservableBeyondBuffer_PreservesAllItems()
    {
        var source = new SynchronousRangeObservable(400);

        var items = new List<int>();
        await foreach (var item in source.AsChannelReader(capacity: 32).ReadAllAsync())
            items.Add(item);

        Assert.Equal(400, items.Count);
        Assert.Equal(Enumerable.Range(0, 400), items);
    }

    [Fact]
    public async Task Catch_CancelledConsumer_DisposesFallbackSubscription()
    {
        using var cancellation = new CancellationTokenSource();
        var fallback = new ProbeFallbackAsyncEnumerable();

        var stream = ReactiveStreamBridge
            .CreateReactiveStream(FaultAfterFirstAsync())
            .Catch(_ => ReactiveStreamBridge.CreateReactiveStream(fallback.Run()));

        var items = new List<int>();
        try
        {
            await foreach (var item in stream.ToAsyncEnumerable(cancellation.Token))
            {
                items.Add(item);
                if (item == 42)
                    cancellation.Cancel();
            }
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Equal(new[] { 1, 42 }, items);
        await fallback.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Retry_CancelledConsumer_DoesNotResubscribeAfterBackoff()
    {
        using var cancellation = new CancellationTokenSource();
        var probe = new RetryProbeAsyncEnumerable();

        var stream = probe.Run()
            .AsReactive()
            .Retry(maxRetries: 5, backoff: TimeSpan.FromMilliseconds(50));

        var consumer = Task.Run(async () =>
        {
            try
            {
                await foreach (var _ in stream.ToAsyncEnumerable(cancellation.Token))
                {
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
        });

        await probe.FirstAttemptReached.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Task.Delay(10);
        cancellation.Cancel();
        await consumer;
        await Task.Delay(150);

        Assert.Equal(1, probe.Attempts);
    }

    [Fact]
    public async Task Where_PredicateFailure_PropagatesInsteadOfFailingSilently()
    {
        var stream = RangeAsync(3)
            .AsReactive()
            .Where(_ => throw new InvalidOperationException("predicate-failed"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in stream.ToAsyncEnumerable())
            {
            }
        });

        Assert.Equal("predicate-failed", error.Message);
    }

    [Fact]
    public async Task Switch_CompletedOuterWithoutInner_CompletesCleanly()
    {
        var stream = EmptyInnerStreamsAsync()
            .AsReactive()
            .Switch<int>();

        var items = new List<int>();
        var consumer = Task.Run(async () =>
        {
            await foreach (var item in stream.ToAsyncEnumerable())
                items.Add(item);
        });

        await consumer.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Empty(items);
    }

    [Fact]
    public async Task Merge_ErrorDisposesSiblingSubscription()
    {
        var sibling = new ProbeNeverEndingAsyncEnumerable();

        var merged = FaultAfterFirstAsync()
            .AsReactive()
            .Merge(sibling.Run().AsReactive());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in merged.ToAsyncEnumerable())
            {
            }
        });

        Assert.Equal("boom", error.Message);
        await sibling.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Zip_CompletedSideDisposesSiblingSubscription()
    {
        var sibling = new ProbeNeverEndingAsyncEnumerable();

        var zipped = RangeAsync(0)
            .AsReactive()
            .Zip(sibling.Run().AsReactive(), (left, right) => left + right);

        var items = new List<int>();
        await foreach (var item in zipped.ToAsyncEnumerable())
            items.Add(item);

        Assert.Empty(items);
        await sibling.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Switch_OuterFailureDisposesActiveInnerSubscription()
    {
        var inner = new ProbeNeverEndingAsyncEnumerable();

        var switched = OuterSwitchFaultAsync(inner.Run().AsReactive())
            .AsReactive()
            .Switch<int>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in switched.ToAsyncEnumerable())
            {
            }
        });

        Assert.Equal("switch-boom", error.Message);
        await inner.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private static async IAsyncEnumerable<int> RangeAsync(int count, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return index;
            await Task.Yield();
        }
    }

    private static async IAsyncEnumerable<IReactiveEventStream<int>> EmptyInnerStreamsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        yield break;
    }

    private static async IAsyncEnumerable<int> FaultAfterFirstAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return 1;
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        throw new InvalidOperationException("boom");
    }

    private static async IAsyncEnumerable<IReactiveEventStream<int>> OuterSwitchFaultAsync(
        IReactiveEventStream<int> inner,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return inner;
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        throw new InvalidOperationException("switch-boom");
    }

    private sealed class SynchronousRangeObservable : IObservable<int>
    {
        private readonly int _count;

        public SynchronousRangeObservable(int count) => _count = count;

        public IDisposable Subscribe(IObserver<int> observer)
        {
            for (var index = 0; index < _count; index++)
                observer.OnNext(index);

            observer.OnCompleted();
            return NoOpDisposable.Instance;
        }
    }

    private sealed class ProbeFallbackAsyncEnumerable
    {
        public TaskCompletionSource<bool> Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<int> Run([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            try
            {
                yield return 42;

                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                }
            }
            finally
            {
                Disposed.TrySetResult(true);
            }
        }
    }

    private sealed class ProbeNeverEndingAsyncEnumerable
    {
        public TaskCompletionSource<bool> Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<int> Run([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            finally
            {
                Disposed.TrySetResult(true);
            }

            yield break;
        }
    }

    private sealed class RetryProbeAsyncEnumerable
    {
        private int _attempts;

        public int Attempts => Volatile.Read(ref _attempts);
        public TaskCompletionSource<bool> FirstAttemptReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<int> Run([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _attempts);
            FirstAttemptReached.TrySetResult(true);
            await Task.Yield();
            if (cancellationToken.IsCancellationRequested)
                yield break;
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("boom");
        }
    }

    private sealed class NoOpDisposable : IDisposable
    {
        public static NoOpDisposable Instance { get; } = new();
        public void Dispose() { }
    }
}