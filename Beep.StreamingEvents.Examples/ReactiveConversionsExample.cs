// ============================================================================
// Example: Reactive Bridge Conversions
// ============================================================================
// Demonstrates converting between IAsyncEnumerable, IObservable, ChannelReader,
// and IReactiveEventStream using ReactiveStreamBridge.
//
// Key classes: ReactiveStreamBridge (ToObservable, ToAsyncEnumerable,
//              ToChannelWriter, CreateReactiveStream)
// ============================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class ReactiveConversionsExample
    {
        public static async Task RunAsync()
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            // ── 1. IAsyncEnumerable → IObservable ─────────────────────────────
            Console.WriteLine("=== IAsyncEnumerable → IObservable ===");

            var asyncSource = GenerateEventsAsync(10, cts.Token);
            IObservable<string> observable = ReactiveStreamBridge.ToObservable(asyncSource, cts.Token);

            observable.Subscribe(new ActionObserver<string>(
                msg => Console.WriteLine($"  Observable received: {msg}"),
                ex => Console.WriteLine($"  Error: {ex.Message}"),
                () => Console.WriteLine("  Observable completed.")));

            await Task.Delay(500, cts.Token);  // Let items flow

            // ── 2. IObservable → IAsyncEnumerable ─────────────────────────────
            Console.WriteLine("\n=== IObservable → IAsyncEnumerable ===");

            var observable2 = ReactiveStreamBridge.ToObservable(
                GenerateEventsAsync(5, cts.Token), cts.Token);

            IAsyncEnumerable<string> asyncEnum = ReactiveStreamBridge.ToAsyncEnumerable(observable2, cts.Token);

            await foreach (var item in asyncEnum.WithCancellation(cts.Token))
            {
                Console.WriteLine($"  AsyncEnum received: {item}");
            }

            // ── 3. ChannelReader → IObservable ────────────────────────────────
            Console.WriteLine("\n=== ChannelReader → IObservable ===");

            var channel = Channel.CreateBounded<string>(32);
            _ = Task.Run(async () =>
            {
                for (int i = 0; i < 5; i++)
                {
                    await channel.Writer.WriteAsync($"channel-item-{i}", cts.Token);
                    await Task.Delay(50, cts.Token);
                }
                channel.Writer.Complete();
            }, cts.Token);

            var channelObservable = ReactiveStreamBridge.ToObservable(channel.Reader, cts.Token);
            channelObservable.Subscribe(new ActionObserver<string>(
                msg => Console.WriteLine($"  Channel→Observable: {msg}"),
                onCompleted: () => Console.WriteLine("  Channel observable completed.")));

            await Task.Delay(500, cts.Token);

            // ── 4. IAsyncEnumerable → IReactiveEventStream ───────────────────
            Console.WriteLine("\n=== IAsyncEnumerable → IReactiveEventStream ===");

            var source = GenerateEventsAsync(8, cts.Token);
            IReactiveEventStream<string> reactiveStream =
                ReactiveStreamBridge.CreateReactiveStream(source, cts.Token);

            // Use reactive operators: filter + buffer
            var filtered = reactiveStream
                .Where(s => s.Contains('3') || s.Contains('5') || s.Contains('7'));

            await foreach (var item in filtered.ToAsyncEnumerable(cts.Token))
            {
                Console.WriteLine($"  Reactive filtered: {item}");
            }

            Console.WriteLine("\nAll conversions demonstrated.");
        }

        private static async IAsyncEnumerable<string> GenerateEventsAsync(
            int count,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            for (int i = 0; i < count; i++)
            {
                if (ct.IsCancellationRequested) yield break;
                yield return $"event-{i}";
                await Task.Delay(50, ct);
            }
        }
    }

    /// <summary>Minimal IObserver adapter for examples (avoids System.Reactive dependency).</summary>
    internal sealed class ActionObserver<T> : IObserver<T>
    {
        private readonly Action<T> _onNext;
        private readonly Action<Exception> _onError;
        private readonly Action _onCompleted;

        public ActionObserver(Action<T> onNext, Action<Exception>? onError = null, Action? onCompleted = null)
        {
            _onNext = onNext ?? throw new ArgumentNullException(nameof(onNext));
            _onError = onError ?? (_ => { });
            _onCompleted = onCompleted ?? (() => { });
        }

        public void OnNext(T value) => _onNext(value);
        public void OnError(Exception error) => _onError(error);
        public void OnCompleted() => _onCompleted();
    }
}
