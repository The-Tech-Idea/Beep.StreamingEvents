using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// W3C TraceContext-compliant implementation of <see cref="IStreamContextPropagator"/>.
    /// Injects/extracts <c>traceparent</c>, <c>tracestate</c>, <c>correlationid</c>, and <c>causationid</c>
    /// headers following Beep streaming header conventions from <see cref="StreamHeaderNames"/>.
    /// </summary>
    public sealed class W3CStreamContextPropagator : IStreamContextPropagator
    {
        /// <inheritdoc />
        public void Inject<T>(EventEnvelope<T> envelope, IDictionary<string, string> carrier)
        {
            if (envelope is null) throw new ArgumentNullException(nameof(envelope));
            if (carrier is null) throw new ArgumentNullException(nameof(carrier));

            var activity = Activity.Current;
            if (activity is not null)
            {
                // W3C traceparent: 00-{traceId}-{spanId}-{flags}
                carrier[StreamHeaderNames.TraceParent] =
                    $"00-{activity.TraceId}-{activity.SpanId}-{(activity.Recorded ? "01" : "00")}";

                if (!string.IsNullOrEmpty(activity.TraceStateString))
                    carrier[StreamHeaderNames.TraceState] = activity.TraceStateString;
            }

            if (!string.IsNullOrEmpty(envelope.CorrelationId))
                carrier[StreamHeaderNames.CorrelationId] = envelope.CorrelationId;

            if (!string.IsNullOrEmpty(envelope.CausationId))
                carrier[StreamHeaderNames.CausationId] = envelope.CausationId;

            if (!string.IsNullOrEmpty(envelope.EventId))
                carrier[StreamHeaderNames.EventId] = envelope.EventId;

            if (!string.IsNullOrEmpty(envelope.EventType))
                carrier[StreamHeaderNames.EventType] = envelope.EventType;

            if (!string.IsNullOrEmpty(envelope.SchemaId))
                carrier[StreamHeaderNames.SchemaId] = envelope.SchemaId;
        }

        /// <inheritdoc />
        public StreamContext Extract(IReadOnlyDictionary<string, string> carrier)
        {
            if (carrier is null) throw new ArgumentNullException(nameof(carrier));

            string traceId = null;
            string spanId = null;
            string traceFlags = null;

            if (carrier.TryGetValue(StreamHeaderNames.TraceParent, out var traceparent)
                && !string.IsNullOrEmpty(traceparent))
            {
                // Parse "00-{traceId}-{spanId}-{flags}"
                var parts = traceparent.Split('-');
                if (parts.Length >= 4)
                {
                    traceId = parts[1];
                    spanId = parts[2];
                    traceFlags = parts[3];
                }
            }

            carrier.TryGetValue(StreamHeaderNames.CorrelationId, out var correlationId);
            carrier.TryGetValue(StreamHeaderNames.CausationId, out var causationId);
            carrier.TryGetValue(StreamHeaderNames.EventId, out var eventId);

            return new StreamContext
            {
                TraceId = traceId,
                SpanId = spanId,
                TraceFlags = traceFlags,
                CorrelationId = correlationId,
                CausationId = causationId,
                EventId = eventId
            };
        }
    }
}
