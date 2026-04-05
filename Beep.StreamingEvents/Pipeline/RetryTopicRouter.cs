using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    // Additional retry-specific header names.
    // Canonical constants also published in StreamHeaderNames (R3-P5-05 G-3).
    // These internal aliases are kept for backward compatibility.
    internal static class RetryHeaders
    {
        public const string RetryLevel     = "x-retry-level";
        public const string RetryAfterMs   = "x-retry-after-ms";
        public const string OriginalTopic  = "x-original-topic";
        public const string FailureReason  = "x-failure-reason";
        public const string OriginalOffset = "x-original-offset";
    }

    /// <summary>
    /// Routes failed events to the appropriate retry topic or the dead-letter queue (DLQ)
    /// according to a <see cref="RetryTopicConfig"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>R3-P5-05 I3:</b> <c>RetryTopicRouter</c> (Path B) and inline retry (Path A
    /// in <c>StreamConsumerRuntime</c>) must never both be active on the same message.
    /// Path B applies in <c>ManagedConsumerRuntime</c>.</para>
    /// <para><b>R3-P5-05 G-1 — infinite redelivery backstop:</b> If the consumer's
    /// <c>ShouldAck</c> returns <c>false</c> for a <c>Failed</c> message, the broker
    /// will redeliver it. Without a broker-level <c>MaxDeliveryCount</c> or explicit
    /// <c>NackAsync</c>, this creates an unbounded redelivery loop. Callers should
    /// configure <c>StreamRetryPolicy</c> or set the broker's <c>MaxDeliveryCount</c>.</para>
    /// </remarks>
    public sealed class RetryTopicRouter
    {
        private readonly RetryTopicConfig  _config;
        private readonly IBrokerAdapter    _broker;
        private readonly IEventSerializer  _serializer;

        /// <param name="config">Retry topology for the originating topic.</param>
        /// <param name="broker">Broker adapter used to publish retry / DLQ messages.</param>
        /// <param name="serializer">Serializer used to encode the payload for the broker.</param>
        public RetryTopicRouter(RetryTopicConfig config, IBrokerAdapter broker, IEventSerializer serializer)
        {
            _config     = config     ?? throw new ArgumentNullException(nameof(config));
            _broker     = broker     ?? throw new ArgumentNullException(nameof(broker));
            _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        }

        // ── Public helpers ────────────────────────────────────────────────────

        /// <summary>
        /// Returns the retry level that should receive the next attempt, or <c>null</c> when
        /// all retry attempts are exhausted and the message must go to the DLQ.
        /// </summary>
        public RetryTopicLevel? GetNextRetryTopic(int currentAttempt)
        {
            var cumulative = 0;
            foreach (var level in _config.Levels)
            {
                cumulative += level.MaxAttempts;
                if (currentAttempt < cumulative)
                    return level;
            }
            return null; // exhausted — must DLQ
        }

        /// <summary>Returns <c>true</c> when <paramref name="currentAttempt"/> has exhausted all retry levels.</summary>
        public bool ShouldSendToDlq(int currentAttempt)
            => GetNextRetryTopic(currentAttempt) is null;

        /// <summary>Returns the delay configured for the given retry level.</summary>
        public TimeSpan GetRetryDelay(RetryTopicLevel level)
            => level?.Delay ?? TimeSpan.Zero;

        // ── Core routing ──────────────────────────────────────────────────────

        /// <summary>
        /// Routes a failed event:
        /// <list type="bullet">
        ///   <item>Permanent error or exhausted retries → publishes <see cref="DlqEnvelope{T}"/> to the DLQ topic.</item>
        ///   <item>Otherwise → stamps retry headers and publishes to the next retry topic.</item>
        /// </list>
        /// </summary>
        /// <typeparam name="T">Payload type.</typeparam>
        /// <param name="envelope">Original event envelope.</param>
        /// <param name="originalMessage">Original broker message (supplies partition and offset metadata).</param>
        /// <param name="exception">The exception that caused the failure.</param>
        /// <param name="currentAttempt">Zero-based delivery attempt count (0 = first attempt).</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        public async Task RouteFailureAsync<T>(
            EventEnvelope<T>    envelope,
            BrokerMessage       originalMessage,
            Exception           exception,
            int                 currentAttempt,
            CancellationToken   cancellationToken = default)
        {
            var nextLevel = GetNextRetryTopic(currentAttempt);

            if (nextLevel is null)
            {
                // All retry levels exhausted — send to DLQ
                await PublishToDlqAsync(envelope, originalMessage, exception, currentAttempt, cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            var targetTopic = _config.GetRetryTopicName(nextLevel);
            var delay       = GetRetryDelay(nextLevel);

            var headers = BuildRetryHeaders(envelope.Headers?.All ?? new Dictionary<string, string>(),
                                            currentAttempt, nextLevel.SuffixName, delay, exception,
                                            envelope.Topic);

            var payloadBytes = _serializer.Serialize(envelope.Payload);

            await _broker.PublishAsync(new BrokerPublishRequest
            {
                Topic          = targetTopic,
                EventId        = envelope.EventId,
                IdempotencyKey = $"{envelope.IdempotencyKey}.retry.{currentAttempt + 1}",
                PartitionKey   = originalMessage.Topic + "-" + originalMessage.Partition,
                PayloadBytes   = payloadBytes.ToArray(),
                ContentType    = _serializer.ContentType,
                Headers        = headers
            }, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Builds a <see cref="DlqEnvelope{T}"/> from the original message and failure details.</summary>
        public DlqEnvelope<T> BuildDlqEnvelope<T>(
            EventEnvelope<T>  envelope,
            BrokerMessage     originalMessage,
            Exception         exception,
            int               retryCount)
        {
            var originalHeaders = originalMessage.Headers
                ?? (IReadOnlyDictionary<string, string>)new Dictionary<string, string>();

            return new DlqEnvelope<T>
            {
                OriginalTopic     = envelope.Topic,
                OriginalPartition = originalMessage.Partition,
                OriginalOffset    = originalMessage.Offset,
                RetryCount        = retryCount,
                FailureReason     = FormatReason(exception),
                LastFailureAt     = DateTimeOffset.UtcNow,
                OriginalEventId   = envelope.EventId,
                OriginalEventType = envelope.EventType,
                OriginalPayload   = envelope.Payload,
                OriginalHeaders   = originalHeaders
            };
        }

        // ── Private helpers ───────────────────────────────────────────────────

        private async Task PublishToDlqAsync<T>(
            EventEnvelope<T>  envelope,
            BrokerMessage     originalMessage,
            Exception         exception,
            int               retryCount,
            CancellationToken ct)
        {
            var dlqEnvelope     = BuildDlqEnvelope(envelope, originalMessage, exception, retryCount);
            var dlqPayloadBytes = _serializer.Serialize(dlqEnvelope);

            var headers = new Dictionary<string, string>
            {
                [StreamHeaderNames.CorrelationId]    = envelope.CorrelationId ?? string.Empty,
                // CorrelationId is set again via StreamHeaderNames for broker compatibility
                [StreamHeaderNames.RetryCount]       = retryCount.ToString(),
                [StreamHeaderNames.DeadLetterReason] = FormatReason(exception),
                [RetryHeaders.OriginalTopic]         = envelope.Topic,
                [RetryHeaders.OriginalOffset]        = originalMessage.Offset.ToString(),
                [RetryHeaders.FailureReason]         = exception.GetType().FullName ?? exception.GetType().Name
            };

            await _broker.PublishAsync(new BrokerPublishRequest
            {
                Topic          = _config.GetDlqTopicName(),
                EventId        = Guid.NewGuid().ToString(),
                IdempotencyKey = $"{envelope.IdempotencyKey}.dlq",
                PartitionKey   = envelope.EventId,
                PayloadBytes   = dlqPayloadBytes.ToArray(),
                ContentType    = _serializer.ContentType,
                Headers        = headers
            }, ct).ConfigureAwait(false);
        }

        private static Dictionary<string, string> BuildRetryHeaders(
            IReadOnlyDictionary<string, string> existing,
            int         attemptIndex,
            string      levelSuffix,
            TimeSpan    delay,
            Exception   exception,
            string      originalTopic)
        {
            var headers = new Dictionary<string, string>(existing, StringComparer.Ordinal)
            {
                [StreamHeaderNames.RetryCount]     = (attemptIndex + 1).ToString(),
                [RetryHeaders.RetryLevel]          = levelSuffix,
                [RetryHeaders.RetryAfterMs]        = ((long)delay.TotalMilliseconds).ToString(),
                [RetryHeaders.OriginalTopic]       = originalTopic,
                [RetryHeaders.FailureReason]       = FormatReason(exception)
            };
            return headers;
        }

        private static string FormatReason(Exception ex)
            => $"{ex.GetType().Name}: {ex.Message}";
    }
}
