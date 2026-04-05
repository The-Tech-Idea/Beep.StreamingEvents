using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Adapts <see cref="EventStreamingCoordinator"/> to the <see cref="IEdgeStreamServer{T}"/> and
    /// <see cref="IEdgeStreamClient{T}"/> contracts, enabling SignalR hub methods and other
    /// server-push/client-upload scenarios to work directly with the coordinator.
    /// <para>
    /// For SignalR streaming:
    /// <list type="bullet">
    /// <item>Hub methods that return <see cref="IAsyncEnumerable{T}"/> can delegate directly to
    /// <see cref="StreamToClientAsync"/>.</item>
    /// <item>Hub methods that accept <see cref="IAsyncEnumerable{T}"/> can delegate to
    /// <see cref="StreamFromClientAsync"/>.</item>
    /// </list>
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para><b>P7-02 G-6 – Retry policy (server→client):</b> The <see cref="StreamRetryPolicy"/>
    /// injected at construction is applied only on the <see cref="StreamFromClientAsync"/> (upload)
    /// path.  <see cref="StreamToClientAsync"/> does not retry failed message deliveries; the
    /// caller should reconnect on stream errors.</para>
    /// </remarks>
    public sealed class EdgeStreamAdapter<T> : IEdgeStreamServer<T>, IEdgeStreamClient<T>
    {
        private readonly IStreamEndpoint _endpoint;
        private readonly string _defaultConsumerGroup;
        private readonly StreamRetryPolicy? _retryPolicy;

        public EdgeStreamAdapter(
            IStreamEndpoint endpoint,
            string defaultConsumerGroup,
            StreamRetryPolicy? retryPolicy = null)
        {
            _endpoint            = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
            _defaultConsumerGroup = defaultConsumerGroup ?? throw new ArgumentNullException(nameof(defaultConsumerGroup));
            _retryPolicy         = retryPolicy;
        }

        // ── Server → Client ───────────────────────────────────────────────────────

        /// <summary>
        /// Streams typed event envelopes from the broker to the caller.
        /// Wrap this in a SignalR hub method (return type <see cref="IAsyncEnumerable{T}"/>)
        /// to push events to connected clients.
        /// Cancellation honours client disconnect / unsubscribe signals.
        /// </summary>
        public async IAsyncEnumerable<EventEnvelope<T>> StreamToClientAsync(
            string topic,
            string consumerGroup,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var subscription = new SubscriptionDescriptor
            {
                TopicName   = topic,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId          = consumerGroup ?? _defaultConsumerGroup,
                    MaxConcurrency   = 1,
                    PreserveOrdering = true,
                    AutoCommit       = false
                }
            };

            // StreamAsync bridges the broker IAsyncEnumerable through a bounded Channel<T>
            await foreach (var received in _endpoint.StreamAsync<T>(subscription, cancellationToken: cancellationToken)
                               .ConfigureAwait(false))
            {
                yield return received.Envelope;

                // Acknowledge as each event is delivered; callers may override ack strategy
                // by extending this adapter or using ConsumeAsync with a custom handler.
                await received.AckContext.AckAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        // ── Client → Server ───────────────────────────────────────────────────────

        /// <summary>
        /// Accepts a client-originated event stream and publishes each envelope via the coordinator.
        /// Bind this to a SignalR hub method that accepts <see cref="IAsyncEnumerable{T}"/>.
        /// On cancellation the loop stops cleanly; partial uploads are not rolled back.
        /// When a <see cref="StreamRetryPolicy"/> was supplied at construction, transient publish
        /// failures are retried according to that policy before propagating.
        /// </summary>
        public async Task StreamFromClientAsync(
            IAsyncEnumerable<EventEnvelope<T>> payload,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(payload);

            var maxAttempts = _retryPolicy?.MaxAttempts ?? 1;

            await foreach (var envelope in payload.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                if (cancellationToken.IsCancellationRequested) break;

                for (var attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    try
                    {
                        await _endpoint.PublishAsync(envelope, cancellationToken).ConfigureAwait(false);
                        break; // success — advance to the next envelope
                    }
                    catch (OperationCanceledException) { throw; }
                    catch when (_retryPolicy is not null && attempt < maxAttempts)
                    {
                        var delay = ComputeRetryDelay(_retryPolicy, attempt);
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    }
                }
            }
        }

        private static TimeSpan ComputeRetryDelay(StreamRetryPolicy policy, int attempt) =>
            policy.BackoffMode switch
            {
                BackoffMode.Fixed  => policy.BaseDelay,
                BackoffMode.Linear => policy.BaseDelay * attempt,
                BackoffMode.Jitter => policy.BaseDelay * attempt * (1 + Random.Shared.NextDouble() * 0.2),
                _                  => TimeSpan.FromMilliseconds(Math.Min(
                                          policy.BaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1),
                                          policy.MaxDelay.TotalMilliseconds))
            };
    }
}
