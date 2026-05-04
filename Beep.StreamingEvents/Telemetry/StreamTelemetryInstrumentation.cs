using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using System.Threading;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Central OpenTelemetry instrumentation surface for the Beep event-streaming subsystem.
    /// <para>
    /// Uses only the built-in .NET <see cref="System.Diagnostics.ActivitySource"/> and
    /// <see cref="System.Diagnostics.Metrics.Meter"/> APIs — no external NuGet packages required.
    /// Consumers opt-in via <c>AddSource("TheTechIdea.Beep.Streaming")</c> and
    /// <c>AddMeter("beep.streaming")</c> in their OTel builder.
    /// </para>
    /// Thread-safe. All members are static; create exactly once per process.
    /// </summary>
    public static class StreamTelemetryInstrumentation
    {
        // ── Diagnostic source identifiers ──────────────────────────────────────

        public const string ActivitySourceName = "TheTechIdea.Beep.Streaming";
        public const string MeterName           = "beep.streaming";
        public const string Version             = "1.0.0";

        // ── ActivitySource (distributed tracing) ──────────────────────────────

        public static readonly ActivitySource Source = new(ActivitySourceName, Version);

        // ── Meter (metrics) ───────────────────────────────────────────────────

        private static readonly Meter _meter = new(MeterName, Version);

        // ── Counters ──────────────────────────────────────────────────────────

        /// <summary>Number of messages successfully sent to the broker.</summary>
        public static readonly Counter<long> MessagesPublished =
            _meter.CreateCounter<long>("beep.streaming.messages.published",
                "messages", "Number of messages successfully published.");

        /// <summary>Number of messages successfully processed by a consumer handler.</summary>
        public static readonly Counter<long> MessagesConsumed =
            _meter.CreateCounter<long>("beep.streaming.messages.consumed",
                "messages", "Number of messages consumed and handled.");

        /// <summary>Number of messages that failed delivery or processing.</summary>
        public static readonly Counter<long> MessagesFailed =
            _meter.CreateCounter<long>("beep.streaming.messages.failed",
                "messages", "Number of messages that failed.");

        /// <summary>Number of messages routed to the dead-letter queue.</summary>
        public static readonly Counter<long> MessagesDeadLettered =
            _meter.CreateCounter<long>("beep.streaming.messages.dead_lettered",
                "messages", "Number of messages sent to the dead-letter topic.");

        /// <summary>Number of message publish/consume retry attempts.</summary>
        public static readonly Counter<long> MessagesRetried =
            _meter.CreateCounter<long>("beep.streaming.messages.retried",
                "messages", "Number of message retry attempts.");

        /// <summary>Number of messages rejected because they were duplicates (idempotency check).</summary>
        public static readonly Counter<long> MessagesDuplicate =
            _meter.CreateCounter<long>("beep.streaming.messages.duplicate",
                "messages", "Number of duplicate messages rejected.");

        /// <summary>Number of times the circuit-breaker transitioned to open state.</summary>
        public static readonly Counter<long> CircuitBreakerTripped =
            _meter.CreateCounter<long>("beep.streaming.circuit_breaker.tripped",
                "events", "Number of times the stream circuit-breaker tripped.");

        /// <summary>Number of messages that failed schema validation.</summary>
        public static readonly Counter<long> SchemaValidationFailed =
            _meter.CreateCounter<long>("beep.streaming.schema.validation_failed",
                "messages", "Number of messages that failed schema validation.");

        /// <summary>
        /// Number of publish or consume requests denied by the rate limiter.
        /// (R3-P5-04 AR-1)
        /// </summary>
        public static readonly Counter<long> MessagesThrottled =
            _meter.CreateCounter<long>("beep.streaming.messages.throttled",
                "messages", "Number of messages throttled by rate limiter.");

        // ── Histograms ────────────────────────────────────────────────────────

        /// <summary>Time (ms) spent inside a consumer handler, including all middleware.</summary>
        public static readonly Histogram<double> HandlerDuration =
            _meter.CreateHistogram<double>("beep.streaming.handler.duration",
                "ms", "Consumer handler execution duration in milliseconds.");

        /// <summary>Time (ms) from calling <c>PublishAsync</c> until the broker confirms the message.</summary>
        public static readonly Histogram<double> PublishLatency =
            _meter.CreateHistogram<double>("beep.streaming.publish.latency",
                "ms", "Broker publish round-trip latency in milliseconds.");

        /// <summary>
        /// End-to-end latency (ms) measured from the timestamp embedded in the event envelope
        /// to the moment the consumer handler begins processing.
        /// </summary>
        public static readonly Histogram<double> EndToEndLatency =
            _meter.CreateHistogram<double>("beep.streaming.end_to_end.latency",
                "ms", "End-to-end message latency (producer timestamp to consumer handler start) in milliseconds.");

        // ── Observable gauge: consumer lag ────────────────────────────────────

        private static IConsumerLagMonitor? _lagMonitor;
        private static ObservableGauge<long>? _consumerLagGauge;

        /// <summary>
        /// Registers an <see cref="IConsumerLagMonitor"/> so that the <c>beep.streaming.consumer.lag</c>
        /// observable gauge is backed by live data.  Call once during startup, before the OTel pipeline
        /// reads its first metric.
        /// </summary>
        public static void RegisterLagGauge(IConsumerLagMonitor lagMonitor)
        {
            _lagMonitor = lagMonitor ?? throw new ArgumentNullException(nameof(lagMonitor));

            if (_consumerLagGauge is not null)
                return; // already registered

            _consumerLagGauge = _meter.CreateObservableGauge<long>(
                "beep.streaming.consumer.lag",
                unit: "messages",
                description: "Total unconsumed message count across all registered consumer groups.",
                observeValues: ObserveLag);
        }

        private static IEnumerable<Measurement<long>> ObserveLag()
        {
            if (_lagMonitor is null)
                yield break;

            // Synchronously snapshot all lags.  The OTel SDK calls this on its own collection cycle,
            // so we must not block for long.  InMemoryLagMonitor returns immediately.
            IReadOnlyList<ConsumerGroupLagReport>? reports = null;
            try
            {
                reports = _lagMonitor switch
                {
                    InMemoryLagMonitor inMemory => inMemory.GetAllLags(),
                    _ => _lagMonitor.GetAllLagsAsync().GetAwaiter().GetResult()
                };
            }
            catch
            {
                yield break;
            }

            if (reports is null) yield break;

            foreach (var report in reports)
            {
                foreach (var snap in report.Snapshots)
                {
                    yield return new Measurement<long>(
                        snap.Lag,
                        new KeyValuePair<string, object?>("messaging.system",          "beep"),
                        new KeyValuePair<string, object?>("messaging.destination",     snap.Topic),
                        new KeyValuePair<string, object?>("messaging.kafka.consumer.group", snap.ConsumerGroup),
                        new KeyValuePair<string, object?>("messaging.kafka.partition", snap.Partition));
                }
            }
        }

        // ── Activity helpers ──────────────────────────────────────────────────

        /// <summary>
        /// Starts a publish span.  Returns <c>null</c> when no listener is attached.
        /// The caller must call <see cref="StopActivity"/> (or dispose the activity) when done.
        /// </summary>
        public static Activity? StartPublishActivity<TPayload>(EventEnvelope<TPayload> envelope)
        {
            var activity = Source.StartActivity(
                name: "beep.stream.publish",
                kind: ActivityKind.Producer);

            if (activity is null) return null;

            activity.SetTag("messaging.system",          "beep");
            activity.SetTag("messaging.operation",       "publish");
            activity.SetTag("messaging.destination",     envelope.Topic);
            activity.SetTag("messaging.destination_kind","topic");
            activity.SetTag("messaging.message_id",      envelope.EventId);

            if (!string.IsNullOrEmpty(envelope.SchemaId))
                activity.SetTag("messaging.beep.schema_id", envelope.SchemaId);

            if (!string.IsNullOrEmpty(envelope.CorrelationId))
                activity.SetTag("messaging.beep.correlation_id", envelope.CorrelationId);

            return activity;
        }

        /// <summary>
        /// Starts a consume span, attempting to restore the trace context from the message headers.
        /// Returns <c>null</c> when no listener is attached.
        /// </summary>
        public static Activity? StartConsumeActivity(BrokerMessage brokerMsg, string consumerGroup)
        {
            ActivityContext parentContext = default;

            if (brokerMsg.Headers is not null &&
                brokerMsg.Headers.TryGetValue(StreamHeaderNames.TraceParent, out var traceparent) &&
                ActivityContext.TryParse(traceparent, null, out var parsed))
            {
                parentContext = parsed;
            }

            var activity = Source.StartActivity(
                "beep.stream.consume",
                ActivityKind.Consumer,
                parentContext);

            if (activity is null) return null;

            activity.SetTag("messaging.system",                    "beep");
            activity.SetTag("messaging.operation",                 "receive");
            activity.SetTag("messaging.destination",               brokerMsg.Topic);
            activity.SetTag("messaging.destination_kind",          "topic");
            activity.SetTag("messaging.message_id",                brokerMsg.EventId);
            activity.SetTag("messaging.kafka.consumer.group",      consumerGroup);
            activity.SetTag("messaging.kafka.partition",           brokerMsg.Partition);
            activity.SetTag("messaging.kafka.offset",              brokerMsg.Offset);

            return activity;
        }

        /// <summary>
        /// Stops and disposes <paramref name="activity"/>, optionally setting an error status
        /// via <paramref name="error"/>.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StopActivity(Activity? activity, Exception? error = null)
        {
            if (activity is null) return;

            if (error is not null)
            {
                activity.SetStatus(ActivityStatusCode.Error, error.Message);
                activity.SetTag("exception.type",    error.GetType().FullName);
                activity.SetTag("exception.message", error.Message);
            }

            activity.Dispose();
        }

        /// <summary>
        /// Stops and disposes <paramref name="activity"/> with extra key/value tags.
        /// </summary>
        public static void StopActivity(Activity? activity, IEnumerable<KeyValuePair<string, object?>>? tags, Exception? error = null)
        {
            if (activity is not null && tags is not null)
                foreach (var (key, value) in tags)
                    activity.SetTag(key, value);

            StopActivity(activity, error);
        }

        // ── Convenience tag builders ──────────────────────────────────────────

        /// <summary>Standard topic tag set used when recording histogram measurements.</summary>
        public static TagList TopicTags(string topic)
        {
            var t = new TagList();
            t.Add("messaging.system",      "beep");
            t.Add("messaging.destination", topic);
            return t;
        }

        /// <summary>Standard consumer tag set used when recording handler-duration measurements.</summary>
        public static TagList ConsumerTags(string topic, string consumerGroup, int partition = -1)
        {
            var t = new TagList();
            t.Add("messaging.system",                 "beep");
            t.Add("messaging.destination",            topic);
            t.Add("messaging.kafka.consumer.group",   consumerGroup);
            if (partition >= 0)
                t.Add("messaging.kafka.partition",    partition);
            return t;
        }
    }
}
