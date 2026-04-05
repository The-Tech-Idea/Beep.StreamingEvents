using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Extension methods that bring reactive stream capabilities to
    /// <see cref="IAsyncEnumerable{T}"/>, <see cref="ChannelReader{T}"/> and <see cref="IObservable{T}"/>.
    /// </summary>
    public static class ReactiveStreamExtensions
    {
        // ── IAsyncEnumerable<T> ───────────────────────────────────────────────

        /// <summary>
        /// Wraps an <see cref="IAsyncEnumerable{T}"/> as a fully-featured
        /// <see cref="IReactiveEventStream{T}"/>.
        /// </summary>
        public static IReactiveEventStream<T> AsReactive<T>(
            this IAsyncEnumerable<T> source,
            CancellationToken cancellationToken = default)
            => ReactiveStreamBridge.CreateReactiveStream(source, cancellationToken);

        // ── ChannelReader<T> ──────────────────────────────────────────────────

        /// <summary>
        /// Wraps a <see cref="ChannelReader{T}"/> as a <see cref="IReactiveEventStream{T}"/>.
        /// </summary>
        public static IReactiveEventStream<T> AsReactive<T>(
            this ChannelReader<T> reader,
            CancellationToken cancellationToken = default)
            => ReactiveStreamBridge.CreateReactiveStream(reader.ReadAllAsync(cancellationToken), cancellationToken);

        // ── IObservable<T> ────────────────────────────────────────────────────

        /// <summary>
        /// Converts an <see cref="IObservable{T}"/> to a pull-based
        /// <see cref="IAsyncEnumerable{T}"/> via a bounded channel.
        /// </summary>
        public static IAsyncEnumerable<T> AsAsyncEnumerable<T>(
            this IObservable<T> observable,
            CancellationToken cancellationToken = default)
            => ReactiveStreamBridge.ToAsyncEnumerable(observable, cancellationToken);

        /// <summary>
        /// Connects an <see cref="IObservable{T}"/> to a bounded channel and returns its reader.
        /// </summary>
        public static ChannelReader<T> AsChannelReader<T>(
            this IObservable<T> observable,
            int capacity = 256,
            CancellationToken cancellationToken = default)
            => new DefaultReactiveEventStream<T>(observable, cancellationToken)
                   .ToChannelReader(capacity, cancellationToken);

        // ── IReactiveEventStream<T> ───────────────────────────────────────────

        /// <summary>
        /// Adapts an <see cref="IReactiveEventStream{T}"/> as an <see cref="IEventConsumer{T}"/>.
        /// </summary>
        public static IEventConsumer<T> AsConsumer<T>(this IReactiveEventStream<T> stream)
            => new RxConsumerAdapter<T>(stream);
    }
}
