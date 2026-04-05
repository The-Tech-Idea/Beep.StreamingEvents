using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ── Builder ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Fluent builder that assembles <see cref="ProducerInterceptorChain"/> and
    /// <see cref="ConsumerInterceptorChain"/> from registered interceptors and built-in policies.
    /// Attach to <see cref="EventStreamingCoordinator.Pipeline"/> and call
    /// <see cref="Build"/> before starting the coordinator.
    /// </summary>
    public sealed class StreamPipelineBuilder
    {
        private readonly List<IProducerInterceptor> _producerInterceptors = new();
        private readonly List<IConsumerInterceptor> _consumerInterceptors = new();

        // ── Registration ──────────────────────────────────────────────────────

        /// <summary>Adds a custom <see cref="IProducerInterceptor"/>.</summary>
        public StreamPipelineBuilder UseProducerInterceptor(IProducerInterceptor interceptor)
        {
            ArgumentNullException.ThrowIfNull(interceptor);
            _producerInterceptors.Add(interceptor);
            return this;
        }

        /// <summary>Adds a custom <see cref="IConsumerInterceptor"/>.</summary>
        public StreamPipelineBuilder UseConsumerInterceptor(IConsumerInterceptor interceptor)
        {
            ArgumentNullException.ThrowIfNull(interceptor);
            _consumerInterceptors.Add(interceptor);
            return this;
        }

        /// <summary>
        /// Adds the built-in correlation ID interceptor.
        /// Generates a UUID <c>x-correlation-id</c> header if the envelope does not already carry one.
        /// </summary>
        public StreamPipelineBuilder UseCorrelationPropagator()
        {
            _producerInterceptors.Add(new CorrelationIdInterceptor());
            _consumerInterceptors.Add(new CorrelationConsumerInterceptor());
            return this;
        }

        /// <summary>
        /// Adds the built-in schema header interceptor.
        /// Stamps <c>x-schema-id</c> and <c>x-event-type</c> from envelope metadata.
        /// </summary>
        public StreamPipelineBuilder UseSchemaHeaderInjector()
        {
            _producerInterceptors.Add(new SchemaHeaderInterceptor());
            return this;
        }

        /// <summary>
        /// Adds the built-in W3C TraceContext interceptor.
        /// Generates or propagates <c>traceparent</c> / <c>tracestate</c> headers using
        /// <see cref="System.Diagnostics.Activity.Current"/>.
        /// </summary>
        public StreamPipelineBuilder UseW3CTraceContextPropagator()
        {
            _producerInterceptors.Add(new W3CTraceContextInterceptor());
            _consumerInterceptors.Add(new W3CTraceContextConsumerInterceptor());
            return this;
        }

        /// <summary>
        /// Adds schema registry producer and consumer interceptors.
        /// The producer interceptor stamps <c>x-schema-id</c> before publish;
        /// the consumer interceptor resolves and validates the schema before the handler runs.
        /// Order = -95 (runs before correlation and W3C interceptors).
        /// </summary>
        public StreamPipelineBuilder UseSchemaRegistry(
            ISchemaRegistry registry,
            StreamSchemaFormat defaultFormat = StreamSchemaFormat.Json)
        {
            ArgumentNullException.ThrowIfNull(registry);
            _producerInterceptors.Add(new SchemaRegistryProducerInterceptor(registry, defaultFormat));
            _consumerInterceptors.Add(new SchemaRegistryConsumerInterceptor(registry));
            return this;
        }

        /// <summary>
        /// Adds telemetry interceptors that record publish latency, handler duration, and
        /// message counts using <see cref="StreamTelemetryInstrumentation"/> (built-in .NET
        /// <see cref="System.Diagnostics.ActivitySource"/> and <see cref="System.Diagnostics.Metrics.Meter"/>).
        /// Call this after <see cref="UseW3CTraceContextPropagator"/> so that traceparent is
        /// already stamped before the publish activity starts.
        /// Order = -70.
        /// </summary>
        public StreamPipelineBuilder UseTelemetryInstrumentation()
        {
            _producerInterceptors.Add(new TelemetryProducerInterceptor());
            _consumerInterceptors.Add(new TelemetryConsumerInterceptor());
            return this;
        }

        // ── Build ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Builds and returns sorted interceptor chains.
        /// May be called multiple times — each call returns a new snapshot.
        /// </summary>
        public (ProducerInterceptorChain Producer, ConsumerInterceptorChain Consumer) Build()
        {
            var producers = _producerInterceptors
                .OrderBy(i => i.Order)
                .ToList();

            var consumers = _consumerInterceptors
                .OrderBy(i => i.Order)
                .ToList();

            return (new ProducerInterceptorChain(producers), new ConsumerInterceptorChain(consumers));
        }
    }

    // ── Chains ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Ordered chain of <see cref="IProducerInterceptor"/> instances.
    /// Created by <see cref="StreamPipelineBuilder.Build"/>.
    /// </summary>
    public sealed class ProducerInterceptorChain
    {
        private readonly IReadOnlyList<IProducerInterceptor> _interceptors;

        internal ProducerInterceptorChain(IReadOnlyList<IProducerInterceptor> interceptors)
            => _interceptors = interceptors;

        /// <summary>Runs all <c>OnBeforePublishAsync</c> hooks in order.</summary>
        public async Task RunBeforePublishAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            foreach (var interceptor in _interceptors)
                await interceptor.OnBeforePublishAsync(context, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Runs all <c>OnAfterPublishAsync</c> hooks in order.</summary>
        public async Task RunAfterPublishAsync(IStreamInterceptorContext context, PublishResult result, CancellationToken cancellationToken)
        {
            foreach (var interceptor in _interceptors)
                await interceptor.OnAfterPublishAsync(context, result, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Ordered chain of <see cref="IConsumerInterceptor"/> instances.
    /// Created by <see cref="StreamPipelineBuilder.Build"/>.
    /// </summary>
    public sealed class ConsumerInterceptorChain
    {
        private readonly IReadOnlyList<IConsumerInterceptor> _interceptors;

        internal ConsumerInterceptorChain(IReadOnlyList<IConsumerInterceptor> interceptors)
            => _interceptors = interceptors;

        /// <summary>Runs all <c>OnBeforeHandleAsync</c> hooks in order.</summary>
        public async Task RunBeforeHandleAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            foreach (var interceptor in _interceptors)
                await interceptor.OnBeforeHandleAsync(context, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Runs all <c>OnAfterHandleAsync</c> hooks in order.</summary>
        public async Task RunAfterHandleAsync(IStreamInterceptorContext context, EventProcessingResult result, CancellationToken cancellationToken)
        {
            foreach (var interceptor in _interceptors)
                await interceptor.OnAfterHandleAsync(context, result, cancellationToken).ConfigureAwait(false);
        }
    }

    // ── Built-in interceptors ─────────────────────────────────────────────────

    /// <summary>
    /// Ensures every outgoing event carries an <c>x-correlation-id</c> header.
    /// Generates a new UUID only when the header is absent.
    /// Order = -100 so it runs before user interceptors.
    /// </summary>
    internal sealed class CorrelationIdInterceptor : IProducerInterceptor
    {
        public int Order => -100;

        public Task OnBeforePublishAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            if (!context.Headers.ContainsKey(StreamHeaderNames.CorrelationId)
                || string.IsNullOrWhiteSpace(context.Headers[StreamHeaderNames.CorrelationId]))
            {
                context.Headers[StreamHeaderNames.CorrelationId] = Guid.NewGuid().ToString("D");
            }

            if (context.Metadata.TryGetValue("eventId", out var eventId) && eventId is string eid)
                context.Headers.TryAdd(StreamHeaderNames.EventId, eid);

            return Task.CompletedTask;
        }

        public Task OnAfterPublishAsync(IStreamInterceptorContext context, PublishResult result, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    /// <summary>Consumer-side correlation propagation: extracts correlation ID into context metadata.</summary>
    internal sealed class CorrelationConsumerInterceptor : IConsumerInterceptor
    {
        public int Order => -100;

        public Task OnBeforeHandleAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            if (context.Headers.TryGetValue(StreamHeaderNames.CorrelationId, out var correlId)
                && !string.IsNullOrWhiteSpace(correlId))
            {
                context.SetMetadata("activeCorrelationId", correlId);
            }
            return Task.CompletedTask;
        }

        public Task OnAfterHandleAsync(IStreamInterceptorContext context, EventProcessingResult result, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    /// <summary>
    /// Stamps <c>x-schema-id</c> and <c>x-event-type</c> headers from envelope metadata.
    /// Order = -90.
    /// </summary>
    internal sealed class SchemaHeaderInterceptor : IProducerInterceptor
    {
        public int Order => -90;

        public Task OnBeforePublishAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            if (context.Metadata.TryGetValue("schemaId", out var schemaId) && schemaId is string sid && !string.IsNullOrWhiteSpace(sid))
                context.Headers.TryAdd(StreamHeaderNames.SchemaId, sid);

            if (context.Metadata.TryGetValue("eventType", out var eventType) && eventType is string et && !string.IsNullOrWhiteSpace(et))
                context.Headers.TryAdd(StreamHeaderNames.EventType, et);

            return Task.CompletedTask;
        }

        public Task OnAfterPublishAsync(IStreamInterceptorContext context, PublishResult result, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    /// <summary>
    /// Injects W3C <c>traceparent</c> from <see cref="System.Diagnostics.Activity.Current"/>
    /// into outgoing publish headers. Order = -80.
    /// </summary>
    internal sealed class W3CTraceContextInterceptor : IProducerInterceptor
    {
        public int Order => -80;

        public Task OnBeforePublishAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            var activity = System.Diagnostics.Activity.Current;
            if (activity != null)
            {
                // W3C format: 00-{traceId}-{spanId}-{flags}
                var traceParent = $"00-{activity.TraceId}-{activity.SpanId}-{(activity.ActivityTraceFlags.HasFlag(System.Diagnostics.ActivityTraceFlags.Recorded) ? "01" : "00")}";
                context.Headers[StreamHeaderNames.TraceParent] = traceParent;

                if (!string.IsNullOrWhiteSpace(activity.TraceStateString))
                    context.Headers[StreamHeaderNames.TraceState] = activity.TraceStateString;
            }
            return Task.CompletedTask;
        }

        public Task OnAfterPublishAsync(IStreamInterceptorContext context, PublishResult result, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    /// <summary>
    /// Extracts W3C <c>traceparent</c> from incoming broker message headers
    /// and stores the parsed trace ID in context metadata. Order = -80.
    /// </summary>
    internal sealed class W3CTraceContextConsumerInterceptor : IConsumerInterceptor
    {
        public int Order => -80;

        public Task OnBeforeHandleAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            if (context.Headers.TryGetValue(StreamHeaderNames.TraceParent, out var traceParent)
                && !string.IsNullOrWhiteSpace(traceParent))
            {
                // Parse: 00-{32hex traceId}-{16hex spanId}-{flags}
                var parts = traceParent.Split('-');
                if (parts.Length >= 4)
                {
                    context.SetMetadata("w3cTraceId", parts[1]);
                    context.SetMetadata("w3cParentSpanId", parts[2]);
                    context.SetMetadata("w3cTraceFlags", parts[3]);
                }
            }

            if (context.Headers.TryGetValue(StreamHeaderNames.TraceState, out var traceState))
                context.SetMetadata("w3cTraceState", traceState);

            return Task.CompletedTask;
        }

        public Task OnAfterHandleAsync(IStreamInterceptorContext context, EventProcessingResult result, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    // ── Telemetry interceptors ─────────────────────────────────────────────────

    /// <summary>
    /// Producer interceptor that records publish latency, message-published counter, and
    /// an OpenTelemetry <see cref="Activity"/> spanning the broker call. Order = -70.
    /// </summary>
    internal sealed class TelemetryProducerInterceptor : IProducerInterceptor
    {
        public int Order => -70;

        public Task OnBeforePublishAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            context.Headers.TryGetValue(StreamHeaderNames.EventId, out var eventId);

            var activity = StreamTelemetryInstrumentation.Source.StartActivity(
                "beep.stream.publish", ActivityKind.Producer);

            if (activity is not null)
            {
                activity.SetTag("messaging.system",          "beep");
                activity.SetTag("messaging.operation",       "publish");
                activity.SetTag("messaging.message_id",      eventId);

                if (context.Metadata.TryGetValue("topic", out var t) && t is string topic)
                    activity.SetTag("messaging.destination", topic);

                if (context.Metadata.TryGetValue("eventType", out var et) && et is string eventType)
                    activity.SetTag("messaging.beep.event_type", eventType);
            }

            context.SetMetadata("telemetry.activity",  activity);
            context.SetMetadata("telemetry.stopwatch", Stopwatch.StartNew());

            return Task.CompletedTask;
        }

        public Task OnAfterPublishAsync(IStreamInterceptorContext context, PublishResult result, CancellationToken cancellationToken)
        {
            var topic = context.Metadata.TryGetValue("topic", out var t) && t is string s ? s : string.Empty;

            if (context.Metadata.TryGetValue("telemetry.stopwatch", out var swObj) && swObj is Stopwatch sw)
            {
                sw.Stop();
                var tags = StreamTelemetryInstrumentation.TopicTags(topic);
                StreamTelemetryInstrumentation.PublishLatency.Record(sw.Elapsed.TotalMilliseconds, tags);
            }

            var succeeded = result?.Success ?? false;
            if (succeeded)
            {
                var tags = StreamTelemetryInstrumentation.TopicTags(topic);
                StreamTelemetryInstrumentation.MessagesPublished.Add(1, tags);
            }
            else
            {
                var tags = StreamTelemetryInstrumentation.TopicTags(topic);
                StreamTelemetryInstrumentation.MessagesFailed.Add(1, tags);
            }

            if (context.Metadata.TryGetValue("telemetry.activity", out var actObj) && actObj is Activity activity)
                StreamTelemetryInstrumentation.StopActivity(activity);

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Consumer interceptor that records handler duration, message-consumed counter, and
    /// an OpenTelemetry <see cref="Activity"/> spanning the handler call. Order = -70.
    /// </summary>
    internal sealed class TelemetryConsumerInterceptor : IConsumerInterceptor
    {
        public int Order => -70;

        public Task OnBeforeHandleAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
        {
            var topic         = context.Metadata.TryGetValue("topic",         out var t)  && t  is string s1 ? s1 : string.Empty;
            var consumerGroup = context.Metadata.TryGetValue("consumerGroup", out var cg) && cg is string s2 ? s2 : string.Empty;

            context.Headers.TryGetValue(StreamHeaderNames.TraceParent, out var traceparent);

            ActivityContext parentCtx = default;
            if (!string.IsNullOrWhiteSpace(traceparent))
                ActivityContext.TryParse(traceparent, null, out parentCtx);

            var activity = StreamTelemetryInstrumentation.Source.StartActivity(
                "beep.stream.consume", ActivityKind.Consumer, parentCtx);

            if (activity is not null)
            {
                activity.SetTag("messaging.system",                 "beep");
                activity.SetTag("messaging.operation",              "receive");
                activity.SetTag("messaging.destination",            topic);
                activity.SetTag("messaging.kafka.consumer.group",   consumerGroup);

                if (context.Metadata.TryGetValue("eventId", out var eid) && eid is string eventId)
                    activity.SetTag("messaging.message_id", eventId);
            }

            context.SetMetadata("telemetry.activity",  activity);
            context.SetMetadata("telemetry.stopwatch", Stopwatch.StartNew());

            return Task.CompletedTask;
        }

        public Task OnAfterHandleAsync(IStreamInterceptorContext context, EventProcessingResult result, CancellationToken cancellationToken)
        {
            var topic         = context.Metadata.TryGetValue("topic",         out var t)  && t  is string s1 ? s1 : string.Empty;
            var consumerGroup = context.Metadata.TryGetValue("consumerGroup", out var cg) && cg is string s2 ? s2 : string.Empty;

            if (context.Metadata.TryGetValue("telemetry.stopwatch", out var swObj) && swObj is Stopwatch sw)
            {
                sw.Stop();
                var tags = StreamTelemetryInstrumentation.ConsumerTags(topic, consumerGroup);
                StreamTelemetryInstrumentation.HandlerDuration.Record(sw.Elapsed.TotalMilliseconds, tags);
            }

            var tags2 = StreamTelemetryInstrumentation.ConsumerTags(topic, consumerGroup);
            switch (result?.Status)
            {
                case EventProcessingStatus.Succeeded:
                case EventProcessingStatus.RetriedAndSucceeded:
                    StreamTelemetryInstrumentation.MessagesConsumed.Add(1, tags2);
                    break;
                case EventProcessingStatus.DeadLettered:
                    StreamTelemetryInstrumentation.MessagesDeadLettered.Add(1, tags2);
                    break;
                case EventProcessingStatus.Skipped:
                    StreamTelemetryInstrumentation.MessagesDuplicate.Add(1, tags2);
                    break;
                default:
                    StreamTelemetryInstrumentation.MessagesFailed.Add(1, tags2);
                    break;
            }

            Exception? ex = context.Metadata.TryGetValue("telemetry.exception", out var exObj) ? exObj as Exception : null;

            if (context.Metadata.TryGetValue("telemetry.activity", out var actObj) && actObj is Activity activity)
                StreamTelemetryInstrumentation.StopActivity(activity, ex);

            return Task.CompletedTask;
        }
    }
}
