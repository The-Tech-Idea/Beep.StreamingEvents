// ============================================================================
// Example: Alerting & Observability — AlertManager, Channels, History
// ============================================================================
// Demonstrates alert rules, notification channels (webhook, delegate),
// evaluation cycles, silence windows, and alert history querying.
//
// Key classes: AlertManager, IAlertNotificationChannel, WebhookAlertChannel,
//              DelegateAlertChannel, AlertEvaluation, AlertHistoryEntry
//
// Config file: alerting.properties
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class AlertingExample
    {
        public static async Task RunAsync(MetricsCollector metricsCollector)
        {
            Console.WriteLine("=== Alerting & Observability Example ===\n");

            // ── 1. Create AlertManager ────────────────────────────────────────
            Console.WriteLine("--- AlertManager Setup ---");
            await using var alertMgr = new AlertManager(metricsCollector);
            Console.WriteLine("  AlertManager created.\n");

            // ── 2. Add notification channels ──────────────────────────────────
            Console.WriteLine("--- Notification Channels ---");

            // Webhook channel (for production — PagerDuty, Slack, etc.)
            using var alertHttpClient = new System.Net.Http.HttpClient();
            var webhookChannel = new WebhookAlertChannel(
                "https://hooks.example.com/alerts",
                alertHttpClient);
            alertMgr.AddChannel(webhookChannel);
            Console.WriteLine($"  Added channel: {webhookChannel.Name}");

            // Delegate channel (for this demo — prints to console)
            var consoleChannel = new DelegateAlertChannel(
                "Console",
                async (entry, ct) =>
                {
                    Console.WriteLine($"  [ALERT] Rule={entry.RuleName}, Severity={entry.Severity}, " +
                                      $"Value={entry.ActualValue:F1} (threshold={entry.Threshold:F1})");
                    await Task.CompletedTask;
                });
            alertMgr.AddChannel(consoleChannel);
            Console.WriteLine($"  Added channel: {consoleChannel.Name}\n");

            // ── 3. Add alert rules ────────────────────────────────────────────
            Console.WriteLine("--- Alert Rules ---");

            await alertMgr.AddRuleAsync(new AlertRuleDto
            {
                RuleId = "high-error-rate",
                Name = "High Error Rate",
                Metric = "messages.failed",
                Threshold = 10.0,
                Operator = "gt",
                Severity = "Critical",
                Duration = "PT5M"
            });
            Console.WriteLine("  Rule 'high-error-rate': messages.failed > 10 (critical)");

            await alertMgr.AddRuleAsync(new AlertRuleDto
            {
                RuleId = "lag-warning",
                Name = "Consumer Lag Warning",
                Metric = "consumer.lag",
                Threshold = 1000.0,
                Operator = "gt",
                Severity = "Warning",
                Duration = "PT10M"
            });
            Console.WriteLine("  Rule 'lag-warning': consumer.lag > 1000 (warning)");

            await alertMgr.AddRuleAsync(new AlertRuleDto
            {
                RuleId = "throughput-drop",
                Name = "Throughput Drop",
                Metric = "messages.published.rate",
                Threshold = 100.0,
                Operator = "lt",
                Severity = "Warning",
                Duration = "PT5M"
            });
            Console.WriteLine("  Rule 'throughput-drop': messages.published.rate < 100 (warning)\n");

            // ── 4. Evaluate rules ─────────────────────────────────────────────
            Console.WriteLine("--- Evaluate Rules ---");
            var evaluations = await alertMgr.EvaluateOnceAsync();

            foreach (var eval in evaluations)
            {
                Console.WriteLine($"  {eval.RuleName}: fired={eval.Fired}, " +
                                  $"value={eval.ActualValue:F1}, threshold={eval.Threshold:F1}, " +
                                  $"at={eval.EvaluatedAt:HH:mm:ss}");
            }
            Console.WriteLine();

            // ── 5. Silence a rule ─────────────────────────────────────────────
            Console.WriteLine("--- Silence Rule ---");
            alertMgr.SilenceRule("lag-warning", TimeSpan.FromHours(2));
            Console.WriteLine("  Silenced 'lag-warning' for 2 hours");

            // Evaluate again — lag-warning should be suppressed
            var postSilence = await alertMgr.EvaluateOnceAsync();
            var lagEval = postSilence.FirstOrDefault(e => e.RuleId == "lag-warning");
            Console.WriteLine($"  lag-warning after silence: fired={lagEval?.Fired ?? false}\n");

            // ── 6. Start continuous evaluation ────────────────────────────────
            Console.WriteLine("--- Continuous Evaluation (3s) ---");
            alertMgr.Start(evaluationInterval: TimeSpan.FromSeconds(1));

            await Task.Delay(TimeSpan.FromSeconds(3));
            Console.WriteLine("  3s of auto-evaluation complete.\n");

            // ── 7. Query alert history ────────────────────────────────────────
            Console.WriteLine("--- Alert History ---");
            var history = alertMgr.GetHistory();
            Console.WriteLine($"  Total entries: {history.Count}");
            foreach (var entry in history)
            {
                Console.WriteLine($"    [{entry.FiredAt:HH:mm:ss}] {entry.RuleName} ({entry.Severity}): " +
                                  $"value={entry.ActualValue:F1}, threshold={entry.Threshold:F1}");
            }
            Console.WriteLine();

            // History for specific rule
            var errorHistory = alertMgr.GetHistoryForRule("high-error-rate");
            Console.WriteLine($"  high-error-rate history: {errorHistory.Count} entries\n");

            // ── 8. Remove a rule ──────────────────────────────────────────────
            Console.WriteLine("--- Remove Rule ---");
            var removed = await alertMgr.RemoveRuleAsync("throughput-drop");
            Console.WriteLine($"  Removed 'throughput-drop': {removed}\n");

            Console.WriteLine("=== Alerting & Observability Example Complete ===");
        }
    }
}
