using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Three-state circuit breaker (Closed → Open → HalfOpen → Closed) around an <see cref="IBrokerAdapter"/>.
    /// <para>
    /// Wrap your broker adapter with this class to prevent cascading failures when the broker
    /// becomes unavailable. Configuration is done through <see cref="CircuitBreakerOptions"/>.
    /// </para>
    /// Publish and subscribe calls are protected. Topic administration calls always pass through.
    /// </summary>
    public sealed class StreamCircuitBreaker : IBrokerAdapter, IDisposable
    {
        private readonly IBrokerAdapter _inner;
        private readonly CircuitBreakerOptions _options;
        private readonly IStreamingRuntimeClock _clock;
        private readonly object _stateLock = new();

        private CircuitState _state = CircuitState.Closed;
        private int _consecutiveFailures;
        private DateTimeOffset _openedAt;
        private bool _disposed;

        public string BrokerType => $"CircuitBreaker({_inner.BrokerType})";

        /// <summary>Current circuit state — observable for health checks.</summary>
        public CircuitState State { get { lock (_stateLock) return _state; } }

        /// <summary>Fired each time the circuit transitions between states.</summary>
        public event EventHandler<CircuitStateChangedEventArgs>? StateChanged;

        public StreamCircuitBreaker(
            IBrokerAdapter inner,
            CircuitBreakerOptions? options = null,
            IStreamingRuntimeClock? clock = null)
        {
            _inner   = inner ?? throw new ArgumentNullException(nameof(inner));
            _options = options ?? CircuitBreakerOptions.Default;
            _clock   = clock ?? SystemStreamingClock.Instance;
        }

        // ── Publish ───────────────────────────────────────────────────────────────

        public async Task<PublishResult> PublishAsync(BrokerPublishRequest request, CancellationToken cancellationToken = default)
        {
            await ThrowIfOpenAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var result = await _inner.PublishAsync(request, cancellationToken).ConfigureAwait(false);
                RecordSuccess();
                return result;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                RecordFailure();
                throw;
            }
        }

        public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync(
            IEnumerable<BrokerPublishRequest> requests,
            CancellationToken cancellationToken = default)
        {
            await ThrowIfOpenAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var result = await _inner.PublishBatchAsync(requests, cancellationToken).ConfigureAwait(false);
                RecordSuccess();
                return result;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                RecordFailure();
                throw;
            }
        }

        // ── Subscribe ─────────────────────────────────────────────────────────────

        public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(
            BrokerSubscribeRequest request,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await ThrowIfOpenAsync(cancellationToken).ConfigureAwait(false);

            await foreach (var msg in _inner.SubscribeAsync(request, cancellationToken).ConfigureAwait(false))
            {
                RecordSuccess();
                yield return msg;
            }
        }

        // ── Ack / Nack ────────────────────────────────────────────────────────────

        public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default) =>
            _inner.AckAsync(request, cancellationToken);

        public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default) =>
            _inner.NackAsync(request, requeue, cancellationToken);

        // ── Topic management — not circuit-protected ──────────────────────────────

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default) =>
            _inner.TopicExistsAsync(topic, cancellationToken);

        public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default) =>
            _inner.EnsureTopicAsync(descriptor, cancellationToken);

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default) =>
            _inner.DeleteTopicAsync(topic, cancellationToken);

        // ── Lifecycle ─────────────────────────────────────────────────────────────

        public async Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            await _inner.ConnectAsync(cancellationToken).ConfigureAwait(false);
            Reset(); // Successful connection resets any accumulated failures.
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default) =>
            _inner.DisconnectAsync(cancellationToken);

        // ── Manual controls (useful for tests / ops runbooks) ─────────────────────

        /// <summary>Forces the circuit open — use during planned maintenance.</summary>
        public void TripOpen() => Transition(CircuitState.Open);

        /// <summary>Forces the circuit closed — use after confirming broker recovery.</summary>
        public void Reset()
        {
            lock (_stateLock)
            {
                _consecutiveFailures = 0;
                Transition(CircuitState.Closed);
            }
        }

        // ── Internal state machine ────────────────────────────────────────────────

        private void RecordSuccess()
        {
            lock (_stateLock)
            {
                if (_state == CircuitState.HalfOpen)
                {
                    _consecutiveFailures = 0;
                    Transition(CircuitState.Closed);
                }
                else if (_state == CircuitState.Closed)
                {
                    _consecutiveFailures = 0;
                }
            }
        }

        private void RecordFailure()
        {
            lock (_stateLock)
            {
                if (_state == CircuitState.HalfOpen)
                {
                    // Probe failed → stay open
                    Transition(CircuitState.Open);
                    return;
                }

                _consecutiveFailures++;
                if (_state == CircuitState.Closed && _consecutiveFailures >= _options.FailureThreshold)
                    Transition(CircuitState.Open);
            }
        }

        private async Task ThrowIfOpenAsync(CancellationToken cancellationToken)
        {
            CircuitState current;
            DateTimeOffset openedAt;

            lock (_stateLock) { current = _state; openedAt = _openedAt; }

            if (current == CircuitState.Closed) return;

            if (current == CircuitState.Open)
            {
                var elapsed = _clock.UtcNow - openedAt;
                if (elapsed >= _options.OpenDuration)
                {
                    lock (_stateLock)
                    {
                        if (_state == CircuitState.Open)
                            Transition(CircuitState.HalfOpen);
                    }
                    return; // allow the probe call through
                }

                throw new CircuitOpenException(
                    _inner.BrokerType,
                    _options.OpenDuration - elapsed);
            }

            // HalfOpen — one probe allowed through at a time
        }

        /// <remarks>Caller must hold <see cref="_stateLock"/>.</remarks>
        private void Transition(CircuitState next)
        {
            var previous = _state;
            if (previous == next) return;
            _state = next;
            if (next == CircuitState.Open) _openedAt = _clock.UtcNow;
            StateChanged?.Invoke(this, new CircuitStateChangedEventArgs(previous, next));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            (_inner as IDisposable)?.Dispose();
        }
    }

    // ── Supporting types ──────────────────────────────────────────────────────────

    public enum CircuitState { Closed, Open, HalfOpen }

    public sealed class CircuitBreakerOptions
    {
        public static readonly CircuitBreakerOptions Default = new();

        /// <summary>Number of consecutive failures before the circuit opens.</summary>
        public int      FailureThreshold { get; init; } = 5;
        /// <summary>How long the circuit stays open before moving to HalfOpen for a probe.</summary>
        public TimeSpan OpenDuration     { get; init; } = TimeSpan.FromSeconds(30);
    }

    public sealed class CircuitStateChangedEventArgs : EventArgs
    {
        public CircuitState Previous { get; }
        public CircuitState Current  { get; }
        public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow;

        public CircuitStateChangedEventArgs(CircuitState previous, CircuitState current)
        {
            Previous = previous;
            Current  = current;
        }
    }

    /// <summary>Thrown when a call is attempted while the circuit is <see cref="CircuitState.Open"/>.</summary>
    public sealed class CircuitOpenException : Exception
    {
        public string BrokerType     { get; }
        public TimeSpan RetryAfter   { get; }

        public CircuitOpenException(string brokerType, TimeSpan retryAfter)
            : base($"Circuit is open for broker '{brokerType}'. Retry after {retryAfter.TotalSeconds:F1}s.")
        {
            BrokerType = brokerType;
            RetryAfter = retryAfter;
        }
    }
}
