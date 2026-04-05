using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    public partial class EventStreamingCoordinator
    {
        // ── Consumer ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Starts a typed consume loop.
        /// Uses <c>await foreach</c> over an <see cref="IAsyncEnumerable{T}"/> receive stream.
        /// Handles idempotency, retries, DLQ routing, and safe commit per event.
        /// </summary>
        public async Task ConsumeAsync<TPayload>(
            SubscriptionDescriptor subscription,
            Func<ReceivedEvent<TPayload>, CancellationToken, Task<EventProcessingResult>> handler,
            StreamRetryPolicy retryPolicy = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(subscription);
            ArgumentNullException.ThrowIfNull(handler);
            ThrowIfNotRunning();

            var brokerRequest = StreamConsumePrimitives.CreateSubscribeRequest(subscription, autoCommit: false);

            await ConsumerRuntime.ConsumeAsync(
                subscription,
                brokerRequest,
                ConsumerChain,
                IncrementDuplicateEventsSkipped,
                handler,
                retryPolicy,
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Bridges <see cref="IAsyncEnumerable{T}"/> receives into a bounded
        /// <see cref="Channel{T}"/> for fan-out worker scenarios.
        /// </summary>
        public IAsyncEnumerable<ReceivedEvent<TPayload>> StreamAsync<TPayload>(
            SubscriptionDescriptor subscription,
            int channelCapacity = 256,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(subscription);
            ThrowIfNotRunning();

            var brokerRequest = StreamConsumePrimitives.CreateSubscribeRequest(
                subscription,
                autoCommit: subscription.GroupPolicy?.AutoCommit ?? false);

            return ConsumerRuntime.StreamAsync<TPayload>(
                subscription,
                brokerRequest,
                channelCapacity,
                cancellationToken);
        }

        private void IncrementDuplicateEventsSkipped() =>
            Interlocked.Increment(ref _duplicateEventsSkipped);
    }
}
