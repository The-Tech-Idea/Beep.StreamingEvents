// ============================================================================
// Example: Retry Policy Configuration
// ============================================================================
// Demonstrates loading retry configuration from a .properties file,
// then using it with consume operations. Also shows building retry
// configs programmatically and exporting them.
//
// Config file: retry.properties
// ============================================================================

using System;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class RetryPolicyExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Load retry policy from config ──────────────────────────────
            var config = BeepStreamConfigFile.Load("retry.properties");
            var policy = config.ToRetryPolicy();

            Console.WriteLine("Loaded retry policy:");
            Console.WriteLine($"  Max Attempts:   {policy.MaxAttempts}");
            Console.WriteLine($"  Base Delay:     {policy.BaseDelay}");
            Console.WriteLine($"  Max Delay:      {policy.MaxDelay}");
            Console.WriteLine($"  Backoff Mode:   {policy.BackoffMode}");
            Console.WriteLine($"  Dead Letter:    {policy.SendToDeadLetterOnExhaustion}");
            Console.WriteLine($"  Non-Retryable:  [{string.Join(", ", policy.NonRetryableExceptions)}]");

            // ── 2. Compute actual delays per attempt ──────────────────────────
            Console.WriteLine("\nDelay schedule:");
            var delay = policy.BaseDelay;
            for (int attempt = 1; attempt <= policy.MaxAttempts; attempt++)
            {
                switch (policy.BackoffMode)
                {
                    case BackoffMode.Fixed:
                        delay = policy.BaseDelay;
                        break;
                    case BackoffMode.Linear:
                        delay = TimeSpan.FromTicks(policy.BaseDelay.Ticks * attempt);
                        break;
                    case BackoffMode.Exponential:
                        delay = TimeSpan.FromTicks(policy.BaseDelay.Ticks * (long)Math.Pow(2, attempt - 1));
                        break;
                }

                if (delay > policy.MaxDelay) delay = policy.MaxDelay;
                Console.WriteLine($"  Attempt {attempt}: {delay.TotalSeconds:F1}s");
            }

            Console.WriteLine($"  After {policy.MaxAttempts} failures: " +
                              (policy.SendToDeadLetterOnExhaustion
                                  ? "→ Dead Letter Queue"
                                  : "→ Dropped"));

            // ── 3. Build a custom policy programmatically ─────────────────────
            var customPolicy = new StreamRetryPolicy
            {
                MaxAttempts = 10,
                BaseDelay = TimeSpan.FromMilliseconds(500),
                MaxDelay = TimeSpan.FromMinutes(5),
                BackoffMode = BackoffMode.Exponential,
                SendToDeadLetterOnExhaustion = true,
                NonRetryableExceptions = new[]
                {
                    "System.FormatException",
                    "System.InvalidOperationException"
                }
            };

            // ── 4. Export to config file ──────────────────────────────────────
            var exported = BeepStreamConfigFile.FromRetryPolicy(customPolicy);
            var outputPath = "retry-custom-exported.properties";
            exported.Save(outputPath);
            Console.WriteLine($"\nCustom retry policy exported to: {outputPath}");

            // ── 5. Verify round-trip ──────────────────────────────────────────
            var reloaded = BeepStreamConfigFile.Load(outputPath);
            var roundTripped = reloaded.ToRetryPolicy();
            Console.WriteLine($"Round-trip verification:");
            Console.WriteLine($"  Max Attempts: {roundTripped.MaxAttempts} (expected: {customPolicy.MaxAttempts})");
            Console.WriteLine($"  Base Delay:   {roundTripped.BaseDelay} (expected: {customPolicy.BaseDelay})");
            Console.WriteLine($"  Max Delay:    {roundTripped.MaxDelay} (expected: {customPolicy.MaxDelay})");
            Console.WriteLine($"  Backoff:      {roundTripped.BackoffMode} (expected: {customPolicy.BackoffMode})");
        }
    }
}
