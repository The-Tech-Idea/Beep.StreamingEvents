using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents;

internal sealed class StreamObservabilityTracker
{
    /// <summary>
    /// Canonical set of counter key strings recognised by <see cref="IncrementCounter"/>
    /// and readable via <see cref="ReadCounter"/>. Admin APIs can use this list for
    /// validation and discovery. (R3-P3-05 G-3)
    /// </summary>
    /// <remarks>
    /// <para><c>"rejected"</c> is an alias for <c>"failed"</c> at the OTel level — both
    /// map to <c>MessagesFailed</c> — but are stored as separate in-process keys.
    /// Admin callers querying "failed" may want to sum both keys. (R3-P3-05 G-5)</para>
    /// </remarks>
    public static readonly IReadOnlyList<string> CanonicalCounterNames = new[]
    {
        "published",
        "consumed",
        "failed",
        "rejected",
        "dead-lettered",
        "duplicate",
        "retried",
        "ingress-bytes",
        "egress-bytes",
        "throttled",
        "circuit-breaker-tripped",
        "schema-validation-failed"
    };

    private readonly ConcurrentDictionary<string, long> _counters = new(StringComparer.OrdinalIgnoreCase);

    public void IncrementLocalCounter(string topic, string counterName, long by = 1)
    {
        _counters.AddOrUpdate(BuildCounterKey(topic, counterName), by, (_, current) => current + by);
    }

    public void IncrementCounter(string topic, string counterName, long by = 1)
    {
        IncrementLocalCounter(topic, counterName, by);

        var tags = StreamTelemetryInstrumentation.TopicTags(topic);
        switch (counterName)
        {
            case "published":
                StreamTelemetryInstrumentation.MessagesPublished.Add(by, tags);
                break;
            case "consumed":
                StreamTelemetryInstrumentation.MessagesConsumed.Add(by, tags);
                break;
            case "rejected":
            case "failed":
                StreamTelemetryInstrumentation.MessagesFailed.Add(by, tags);
                break;
            case "dead-lettered":
                StreamTelemetryInstrumentation.MessagesDeadLettered.Add(by, tags);
                break;
            case "duplicate":
                StreamTelemetryInstrumentation.MessagesDuplicate.Add(by, tags);
                break;
            case "retried":
                StreamTelemetryInstrumentation.MessagesRetried.Add(by, tags);
                break;
            case "throttled":
                StreamTelemetryInstrumentation.MessagesThrottled.Add(by, tags);
                break;
            case "circuit-breaker-tripped":
                StreamTelemetryInstrumentation.CircuitBreakerTripped.Add(by, tags);
                break;
            case "schema-validation-failed":
                StreamTelemetryInstrumentation.SchemaValidationFailed.Add(by, tags);
                break;
        }
    }

    public long ReadCounter(string topic, string counterName) =>
        _counters.TryGetValue(BuildCounterKey(topic, counterName), out var value) ? value : 0L;

    public void ResetCounters(string topic)
    {
        foreach (var key in _counters.Keys)
        {
            if (key.StartsWith(topic + "::", StringComparison.OrdinalIgnoreCase))
                _counters[key] = 0;
        }
    }

    public void EmitTrace(string action, string topic, string eventId, string correlationId = null)
    {
        // Intentionally left as a hook point. OTel spans are started by the
        // telemetry interceptors in the coordinator pipeline.
    }

    public StreamMetrics SnapshotMetrics(string topic, string consumerGroup = null)
    {
        return new StreamMetrics
        {
            Topic = topic,
            ConsumerGroup = consumerGroup,
            MessagesPublished = ReadCounter(topic, "published"),
            MessagesConsumed = ReadCounter(topic, "consumed"),
            MessagesRejected = ReadCounter(topic, "rejected"),
            MessagesDeadLettered = ReadCounter(topic, "dead-lettered"),
            MessagesDuplicate = ReadCounter(topic, "duplicate"),
            WindowStart = DateTime.UtcNow,
            WindowEnd = DateTime.UtcNow
        };
    }

    private static string BuildCounterKey(string topic, string counterName) => $"{topic}::{counterName}";
}