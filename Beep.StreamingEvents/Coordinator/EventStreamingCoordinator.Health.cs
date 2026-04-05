using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    public partial class EventStreamingCoordinator
    {
        // ── Health ────────────────────────────────────────────────────────────────

        private readonly StreamHealthEvaluator _healthEvaluator = new();

        /// <summary>
        /// Returns the current health snapshot for a registered topic + consumer group pair.
        /// SLO thresholds are evaluated against any registered <see cref="StreamSloProfile"/>.
        /// </summary>
        public StreamHealthReport GetHealth(string topicName, string consumerGroupId = null)
            => _healthEvaluator.GetHealth(
                topicName,
                consumerGroupId,
                _running,
                ResolveSloProfile(topicName, consumerGroupId),
                GetCurrentLag,
                GetCurrentErrorRate,
                GetCurrentLatencyP99);

        /// <summary>
        /// Evaluates all registered SLO profiles and returns alert records for any violations.
        /// </summary>
        public IReadOnlyList<StreamAlertRecord> EvaluateAlerts() =>
            _healthEvaluator.EvaluateAlerts(
                _sloProfiles.Values,
                _running,
                GetCurrentLag,
                GetCurrentErrorRate,
                GetCurrentLatencyP99);

        private StreamSloProfile? ResolveSloProfile(string topicName, string? consumerGroupId)
        {
            if (string.IsNullOrWhiteSpace(consumerGroupId))
                return null;

            return _sloProfiles.TryGetValue(SloKey(topicName, consumerGroupId), out var sloProfile)
                ? sloProfile
                : null;
        }

        // ── Metric hooks ──────────────────────────────────────────────────────
        // WARNING: These base implementations return 0, meaning EvaluateAlerts()
        // will never fire in production. Override in a subclass or inject an
        // IStreamingDiagnostics implementation that provides real metric values.
        // See R3-P2-02 G1 / R3-P2-04 G4 for the design recommendation.

        protected virtual long GetCurrentLag(string topic, string consumerGroup) => 0;
        protected virtual double GetCurrentErrorRate(string topic, string consumerGroup) => 0;
        protected virtual double GetCurrentLatencyP99(string topic, string consumerGroup) => 0;
    }
}
