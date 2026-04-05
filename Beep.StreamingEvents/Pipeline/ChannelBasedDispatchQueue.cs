using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Bounded in-process dispatch queue backed by <see cref="Channel{T}"/>.
    /// Supports single-producer / multi-consumer fan-out.
    /// Use <see cref="BoundedChannelFullMode.Wait"/> for durable flows;
    /// set <paramref name="dropOnFull"/> for lossy telemetry flows.
    /// </summary>
    public sealed class ChannelBasedDispatchQueue<T> : IDisposable
    {
        private readonly Channel<T> _channel;
        private readonly int _capacity;
        private bool _disposed;

        public int Capacity => _capacity;

        /// <summary>Approximate number of items currently buffered.</summary>
        public int Count => _channel.Reader.Count;

        public ChannelBasedDispatchQueue(int capacity = 1024, bool dropOnFull = false)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _capacity = capacity;

            var options = new BoundedChannelOptions(capacity)
            {
                FullMode              = dropOnFull ? BoundedChannelFullMode.DropOldest : BoundedChannelFullMode.Wait,
                SingleWriter          = false,
                SingleReader          = false,
                AllowSynchronousContinuations = false
            };

            _channel = Channel.CreateBounded<T>(options);
        }

        // ── Writer ──────────────────────────────────────────────────────────────

        /// <summary>Writes an item; awaits backpressure when the channel is full (Wait mode).</summary>
        public ValueTask EnqueueAsync(T item, CancellationToken cancellationToken = default) =>
            _channel.Writer.WriteAsync(item, cancellationToken);

        /// <summary>Attempts to write without blocking. Returns false when full (Drop modes).</summary>
        public bool TryEnqueue(T item) => _channel.Writer.TryWrite(item);

        /// <summary>Signals that no more items will be enqueued.</summary>
        public void Complete(Exception error = null) => _channel.Writer.TryComplete(error);

        // ── Reader ──────────────────────────────────────────────────────────────

        /// <summary>Consumes all items as an <see cref="IAsyncEnumerable{T}"/> stream.</summary>
        public IAsyncEnumerable<T> ReadAllAsync(CancellationToken cancellationToken = default) =>
            _channel.Reader.ReadAllAsync(cancellationToken);

        /// <summary>Reads a single item; waits until one is available.</summary>
        public ValueTask<T> DequeueAsync(CancellationToken cancellationToken = default) =>
            _channel.Reader.ReadAsync(cancellationToken);

        /// <summary>Tries to read without blocking.</summary>
        public bool TryDequeue(out T item) => _channel.Reader.TryRead(out item);

        /// <summary>Returns true when the channel has been completed and drained.</summary>
        public bool IsCompleted => _channel.Reader.Completion.IsCompleted;

        // ── IDisposable ─────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _channel.Writer.TryComplete();
        }
    }
}
