using System;

namespace TheTechIdea.Beep.StreamandEvents
{
    public partial class EventStreamingCoordinator
    {
        // ── Observability ──────────────────────────────────────────────────────────

        // Fallback in-process counters retained for backward-compat / non-OTel scenarios.
        // When OTel is configured the same increments also flow through
        // StreamTelemetryInstrumentation counters (via TelemetryProducerInterceptor /
        // TelemetryConsumerInterceptor in the pipeline).
        private readonly StreamObservabilityTracker _observability = new();

        /// <summary>
        /// Increments a named observability counter (topic-scoped).
        /// Also delegates to <see cref="StreamTelemetryInstrumentation"/> when the counter name
        /// maps to a known OTel counter so that both code paths stay in sync.
        /// </summary>
        public void IncrementCounter(string topic, string counterName, long by = 1) =>
            _observability.IncrementCounter(topic, counterName, by);

        internal void IncrementLocalCounter(string topic, string counterName, long by = 1) =>
            _observability.IncrementLocalCounter(topic, counterName, by);

        /// <summary>Returns the current value of a named counter, or 0 if unknown.</summary>
        public long ReadCounter(string topic, string counterName) =>
            _observability.ReadCounter(topic, counterName);

        /// <summary>Resets all fallback counters for a topic (e.g. at window boundary).</summary>
        public void ResetCounters(string topic) => _observability.ResetCounters(topic);

        /// <summary>
        /// Emits a trace event.  When an OTel listener is attached this is a no-op because
        /// <see cref="StreamTelemetryInstrumentation"/> activities already carry the same data.
        /// </summary>
        public void EmitTrace(string action, string topic, string eventId, string correlationId = null) =>
            _observability.EmitTrace(action, topic, eventId, correlationId);

        /// <summary>
        /// Snapshot of current fallback counters as a <see cref="StreamMetrics"/> model.
        /// </summary>
        public StreamMetrics SnapshotMetrics(string topic, string consumerGroup = null) =>
            _observability.SnapshotMetrics(topic, consumerGroup);
    }
}
