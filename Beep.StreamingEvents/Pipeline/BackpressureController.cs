using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Monitors channel depth and processing latency to apply dynamic backpressure.
    /// When the queue depth exceeds <see cref="HighWatermark"/> the controller signals
    /// producers to pause; when it falls below <see cref="LowWatermark"/> it re-opens.
    /// </summary>
    /// <remarks>
    /// <para><b>R3-P5-01 P-3 — CPU characteristics:</b> Backpressure pauses the consume
    /// loop by spin-waiting with <c>Task.Delay(10)</c> ms polls. Under high throughput
    /// this can accumulate measurable CPU usage (R3-P5-01 G-4). The 10 ms granularity
    /// is intentional (avoids kernel synchronisation overhead).</para>
    /// </remarks>
    public sealed class BackpressureController
    {
        private readonly int _highWatermark;
        private readonly int _lowWatermark;
        private volatile bool _isPressured;
        private DateTime? _pressuredSince;

        /// <summary>Total accumulated backpressure duration.</summary>
        public TimeSpan TotalBackpressureDuration { get; private set; } = TimeSpan.Zero;

        public bool IsPressured => _isPressured;

        public BackpressureController(int highWatermark = 800, int lowWatermark = 400)
        {
            if (highWatermark <= lowWatermark)
                throw new ArgumentException("highWatermark must exceed lowWatermark.");

            _highWatermark = highWatermark;
            _lowWatermark  = lowWatermark;
        }

        /// <summary>
        /// Should be called by producers before enqueueing.
        /// Awaits until pressure is released when the queue is over the high-water mark.
        /// </summary>
        public async ValueTask WaitIfPressuredAsync(CancellationToken cancellationToken = default)
        {
            while (_isPressured && !cancellationToken.IsCancellationRequested)
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Called when a new item is written to the queue.</summary>
        public void OnEnqueue(int currentDepth)
        {
            if (!_isPressured && currentDepth >= _highWatermark)
            {
                _isPressured  = true;
                _pressuredSince = DateTime.UtcNow;
            }
        }

        /// <summary>Called when an item is dequeued and processed.</summary>
        public void OnDequeue(int currentDepth)
        {
            if (_isPressured && currentDepth <= _lowWatermark)
            {
                _isPressured = false;
                if (_pressuredSince.HasValue)
                {
                    TotalBackpressureDuration += DateTime.UtcNow - _pressuredSince.Value;
                    _pressuredSince = null;
                }
            }
        }

        public void Reset()
        {
            _isPressured    = false;
            _pressuredSince = null;
            TotalBackpressureDuration = TimeSpan.Zero;
        }
    }
}
