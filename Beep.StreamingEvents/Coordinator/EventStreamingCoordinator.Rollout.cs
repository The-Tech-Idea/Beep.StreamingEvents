using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    // Rollout governance partial — wave advancement, KPI gate evaluation, rollback coordination.
    public partial class EventStreamingCoordinator
    {
        private readonly ConcurrentDictionary<string, StreamRolloutPlan> _rolloutPlans =
            new(StringComparer.OrdinalIgnoreCase);

        private readonly List<RolloutAuditRecord> _rolloutAudit = new();
        private readonly object _auditLock = new();

        // ── Plan Registration ─────────────────────────────────────────────────────

        public void RegisterRolloutPlan(StreamRolloutPlan plan)
        {
            ArgumentNullException.ThrowIfNull(plan);
            _rolloutPlans[plan.PlanId] = plan;
        }

        public bool TryGetRolloutPlan(string planId, out StreamRolloutPlan plan) =>
            _rolloutPlans.TryGetValue(planId, out plan!);

        // ── KPI Gate Evaluation ───────────────────────────────────────────────────

        /// <summary>
        /// Evaluates all <see cref="RolloutKpiGate"/> entries for the given wave.
        /// <paramref name="metricReader"/> is called once per gate to obtain the current value.
        /// Returns <c>true</c> only when every gate passes; records each result in the audit trail.
        /// </summary>
        public bool EvaluateWaveGates(
            StreamRolloutPlan plan,
            RolloutWave wave,
            Func<string, double> metricReader)
        {
            ArgumentNullException.ThrowIfNull(plan);
            ArgumentNullException.ThrowIfNull(wave);
            ArgumentNullException.ThrowIfNull(metricReader);

            foreach (var gate in wave.Gates)
            {
                double current = metricReader(gate.MetricName);
                bool passed = gate.Operator switch
                {
                    RolloutGateOperator.LessThan           => current < gate.Threshold,
                    RolloutGateOperator.LessThanOrEqual    => current <= gate.Threshold,
                    RolloutGateOperator.GreaterThan        => current > gate.Threshold,
                    RolloutGateOperator.GreaterThanOrEqual => current >= gate.Threshold,
                    RolloutGateOperator.Equal              => Math.Abs(current - gate.Threshold) < 1e-9,
                    _                                       => false
                };

                AppendAudit(plan.PlanId, wave.WaveId,
                    action:  $"gate:{gate.MetricName}",
                    passed:  passed,
                    detail:  $"value={current:F4} threshold={gate.Threshold} op={gate.Operator}");

                if (!passed) return false;
            }

            return true;
        }

        // ── Advance / Pause ───────────────────────────────────────────────────────

        /// <summary>Records that a wave is being manually advanced to the next soak period.</summary>
        public void RecordWaveAdvance(string planId, string waveId)
        {
            AppendAudit(planId, waveId, "advance", passed: true);
        }

        /// <summary>Records that a rollout has been paused pending investigation.</summary>
        public void RecordRolloutPause(string planId, string waveId, string? reason = null)
        {
            AppendAudit(planId, waveId, "pause", passed: false, detail: reason);
        }

        // ── Rollback ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Executes a rollback action (e.g. re-route consumers to the previous topic version)
        /// and records the outcome in the audit trail.
        /// </summary>
        public async Task ExecuteRollbackAsync(
            StreamRolloutPlan plan,
            Func<Task> rollbackAction,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(plan);
            ArgumentNullException.ThrowIfNull(rollbackAction);

            try
            {
                await rollbackAction().WaitAsync(cancellationToken).ConfigureAwait(false);
                AppendAudit(plan.PlanId, "rollback", "execute", passed: true,
                    detail: $"ReversionTo:{plan.RollbackTopicName}");
            }
            catch (Exception ex)
            {
                AppendAudit(plan.PlanId, "rollback", "execute", passed: false, detail: ex.Message);
                throw;
            }
        }

        // ── Audit Trail ───────────────────────────────────────────────────────────

        /// <summary>Returns all audit records for the given rollout plan in insertion order.</summary>
        public IReadOnlyList<RolloutAuditRecord> GetRolloutAudit(string planId)
        {
            lock (_auditLock)
            {
                var result = new List<RolloutAuditRecord>();
                foreach (var r in _rolloutAudit)
                    if (string.Equals(r.PlanId, planId, StringComparison.OrdinalIgnoreCase))
                        result.Add(r);
                return result;
            }
        }

        private void AppendAudit(string planId, string waveId, string action, bool passed, string? detail = null)
        {
            var record = new RolloutAuditRecord
            {
                PlanId     = planId,
                WaveId     = waveId,
                Action     = action,
                Passed     = passed,
                OccurredAt = DateTimeOffset.UtcNow,
                Detail     = detail
            };
            lock (_auditLock) _rolloutAudit.Add(record);
        }
    }
}
