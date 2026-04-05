using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Bounded-concurrency worker pool for consumer event dispatch.
    /// <para>
    /// Bridges a broker stream into a controlled set of handler tasks so that
    /// <see cref="MaxConcurrency"/> events are processed simultaneously at most.
    /// Backpressure is applied to the caller of <see cref="DispatchAsync"/> when the
    /// internal queue reaches <paramref name="queueCapacity"/>.
    /// </para>
    /// Shutdown: call <see cref="StopAsync"/> to drain, which completes the writer and
    /// waits for in-flight handlers up to the caller's <see cref="CancellationToken"/> timeout.
    /// </summary>
    public sealed class ConsumerWorkerPool<TPayload> : IDisposable
    {
        private readonly Channel<ReceivedEvent<TPayload>> _queue;
        private readonly Func<ReceivedEvent<TPayload>, CancellationToken, Task> _handler;
        private readonly int _concurrency;
        private readonly CancellationTokenSource _cts = new();
        private readonly List<Task> _workers = new();
        private bool _started;
        private bool _disposed;

        /// <summary>How many worker tasks are running.</summary>
        public int MaxConcurrency => _concurrency;

        public ConsumerWorkerPool(
            Func<ReceivedEvent<TPayload>, CancellationToken, Task> handler,
            int concurrency   = 4,
            int queueCapacity = 1024)
        {
            ArgumentNullException.ThrowIfNull(handler);
            if (concurrency < 1)   throw new ArgumentOutOfRangeException(nameof(concurrency));
            if (queueCapacity < 1) throw new ArgumentOutOfRangeException(nameof(queueCapacity));

            _handler     = handler;
            _concurrency = concurrency;
            _queue       = Channel.CreateBounded<ReceivedEvent<TPayload>>(
                new BoundedChannelOptions(queueCapacity)
                {
                    FullMode                     = BoundedChannelFullMode.Wait,
                    SingleWriter                 = true,   // only one producer feeds the pool
                    SingleReader                 = false,  // workers compete for items
                    AllowSynchronousContinuations = false
                });
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────────

        /// <summary>Starts the worker tasks. Must be called before <see cref="DispatchAsync"/>.</summary>
        public void Start()
        {
            if (_started) return;
            _started = true;
            for (int i = 0; i < _concurrency; i++)
                _workers.Add(WorkerLoopAsync(_cts.Token));
        }

        /// <summary>
        /// Drains the queue and waits for in-flight work to finish.
        /// Call during graceful shutdown; pass a deadline via <paramref name="cancellationToken"/>.
        /// </summary>
        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            _queue.Writer.TryComplete();
            try
            {
                await Task.WhenAll(_workers).WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Drain deadline exceeded; workers will be abandoned. Best-effort.
                _cts.Cancel();
            }
        }

        // ── Dispatch ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Enqueues an event for processing. Applies backpressure (awaits write) when the
        /// internal queue is at capacity.
        /// </summary>
        public ValueTask DispatchAsync(ReceivedEvent<TPayload> ev, CancellationToken cancellationToken = default) =>
            _queue.Writer.WriteAsync(ev, cancellationToken);

        // ── Workers ───────────────────────────────────────────────────────────────

        private async Task WorkerLoopAsync(CancellationToken cancellationToken)
        {
            await foreach (var ev in _queue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                if (cancellationToken.IsCancellationRequested) break;
                try
                {
                    await _handler(ev, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // Handler exceptions are the caller's responsibility (retry/DLQ policy).
                    // The pool keeps running to protect other events.
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _cts.Cancel();
            _cts.Dispose();
        }
    }
}
