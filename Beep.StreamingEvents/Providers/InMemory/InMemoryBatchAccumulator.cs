using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// In-memory implementation of <see cref="IBatchAccumulator{T}"/>.
    /// Items are written via the <c>WaitToWriteAsync</c> pattern into an internal
    /// <see cref="Channel{T}"/> reader loop; size/count/age/idle triggers fire
    /// the <see cref="OnBatchReady"/> event and complete a pending <see cref="FlushAsync"/> call.
    /// </summary>
    public sealed class InMemoryBatchAccumulator<T> : IBatchAccumulator<T>, IAsyncDisposable
    {
        private readonly BatchAccumulatorOptions _opts;
        private readonly Channel<(T Item, long SizeBytes)> _ingress;
        private readonly CancellationTokenSource _cts = new();
        private readonly SemaphoreSlim _flushLock = new(1, 1);

        // The current in-flight batch (guarded by _flushLock).
        private List<T>       _buffer       = new();
        private long          _bufferBytes;
        private DateTimeOffset _batchStart  = DateTimeOffset.UtcNow;
        private DateTimeOffset _lastWrite   = DateTimeOffset.UtcNow;

        // Used by FlushAsync to await a pending flush result.
        private TaskCompletionSource<IReadOnlyList<T>>? _pendingFlush;

        private readonly Timer _ageTimer;

        public int  PendingCount => _buffer.Count;
        public long PendingBytes => Interlocked.Read(ref _bufferBytes);

        public event EventHandler<BatchReadyArgs<T>>? OnBatchReady;

        public InMemoryBatchAccumulator(BatchAccumulatorOptions? options = null)
        {
            _opts    = options ?? new BatchAccumulatorOptions();
            _ingress = Channel.CreateUnbounded<(T, long)>(
                new UnboundedChannelOptions { SingleWriter = false, AllowSynchronousContinuations = false });

            // Start background processor.
            _ = Task.Run(ProcessIngressAsync);

            // Periodic timer for MaxAge and Idle triggers.
            _ageTimer = new Timer(OnTimerFired, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }

        // ── AccumulateAsync ───────────────────────────────────────────────────

        public async Task<bool> AccumulateAsync(T item, long sizeBytes, CancellationToken ct = default)
        {
            // WaitToWriteAsync pattern per plan spec.
            while (await _ingress.Writer.WaitToWriteAsync(ct).ConfigureAwait(false))
            {
                if (_ingress.Writer.TryWrite((item, sizeBytes)))
                    break;
            }

            // Return true as a hint if a flush was likely triggered (not guaranteed synchronous).
            return (PendingCount >= _opts.MaxCount && HasFlag(BatchTrigger.MaxCount))
                || (PendingBytes >= _opts.MaxSizeBytes && HasFlag(BatchTrigger.MaxSizeBytes));
        }

        // ── FlushAsync ────────────────────────────────────────────────────────

        public async Task<IReadOnlyList<T>> FlushAsync(CancellationToken ct = default)
        {
            await _flushLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return DoFlush(BatchTrigger.MaxCount);  // use MaxCount as a "manual" reason placeholder
            }
            finally { _flushLock.Release(); }
        }

        // ── Background processor ──────────────────────────────────────────────

        private async Task ProcessIngressAsync()
        {
            try
            {
                await foreach (var (item, bytes) in _ingress.Reader.ReadAllAsync(_cts.Token)
                                   .ConfigureAwait(false))
                {
                    await _flushLock.WaitAsync(_cts.Token).ConfigureAwait(false);
                    try
                    {
                        _buffer.Add(item);
                        Interlocked.Add(ref _bufferBytes, bytes);
                        _lastWrite = DateTimeOffset.UtcNow;

                        if (HasFlag(BatchTrigger.MaxCount) && _buffer.Count >= _opts.MaxCount)
                            DoFlush(BatchTrigger.MaxCount);
                        else if (HasFlag(BatchTrigger.MaxSizeBytes) && _bufferBytes >= _opts.MaxSizeBytes)
                            DoFlush(BatchTrigger.MaxSizeBytes);
                    }
                    finally { _flushLock.Release(); }
                }
            }
            catch (OperationCanceledException) { /* shutdown */ }
        }

        // ── Timer callback ────────────────────────────────────────────────────

        private void OnTimerFired(object? _)
        {
            if (_buffer.Count == 0) return;
            if (!_flushLock.Wait(0)) return;  // Skip if lock is busy.
            try
            {
                var age  = DateTimeOffset.UtcNow - _batchStart;
                var idle = DateTimeOffset.UtcNow - _lastWrite;

                if (HasFlag(BatchTrigger.MaxAge) && age >= _opts.MaxAge)
                {
                    DoFlush(BatchTrigger.MaxAge);
                }
                else if (HasFlag(BatchTrigger.Idle)
                      && _opts.IdleFlushAfter.HasValue
                      && idle >= _opts.IdleFlushAfter.Value)
                {
                    DoFlush(BatchTrigger.Idle);
                }
            }
            finally { _flushLock.Release(); }
        }

        // ── Core flush (caller must hold _flushLock) ──────────────────────────

        private IReadOnlyList<T> DoFlush(BatchTrigger trigger)
        {
            if (_buffer.Count == 0) return Array.Empty<T>();

            var batch       = _buffer;
            var totalBytes  = _bufferBytes;
            var batchAge    = DateTimeOffset.UtcNow - _batchStart;

            _buffer      = new List<T>();
            _bufferBytes = 0;
            _batchStart  = DateTimeOffset.UtcNow;
            _lastWrite   = DateTimeOffset.UtcNow;

            var args = new BatchReadyArgs<T>
            {
                Batch            = batch,
                TriggerReason    = trigger,
                AccumulatedBytes = totalBytes,
                BatchAge         = batchAge,
                FlushTime        = DateTimeOffset.UtcNow
            };

            // Complete pending FlushAsync awaiter if any.
            _pendingFlush?.TrySetResult(batch);
            _pendingFlush = null;

            OnBatchReady?.Invoke(this, args);
            return batch;
        }

        // ── DisposeAsync ──────────────────────────────────────────────────────

        public async ValueTask DisposeAsync()
        {
            _ageTimer.Dispose();
            _ingress.Writer.TryComplete();
            _cts.Cancel();

            // Flush any remaining items.
            await _flushLock.WaitAsync().ConfigureAwait(false);
            try { DoFlush(BatchTrigger.MaxAge); }
            finally
            {
                _flushLock.Release();
                _flushLock.Dispose();
                _cts.Dispose();
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private bool HasFlag(BatchTrigger flag) => (_opts.Triggers & flag) == flag;
    }
}
