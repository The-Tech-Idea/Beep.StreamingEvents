// ============================================================================
// Example: Config Validator — Rule-Based Configuration Validation
// ============================================================================
// Demonstrates the ConfigValidator with pluggable validation rules for
// checking BeepStreamingOptions before deployment.
//
// Key classes: ConfigValidator, IConfigRule, RequiredFieldRule, RangeRule,
//              ConfigValidationResult, ConfigDiagnostic, ConfigSeverity
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Config;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // ── Custom validation rule ────────────────────────────────────────────────

    /// <summary>Warns if partition count is not a power of two.</summary>
    public sealed class PowerOfTwoPartitionRule : IConfigRule
    {
        public ConfigDiagnostic? Evaluate(object config)
        {
            if (config is BeepStreamingOptions opts && opts.DefaultPartitionCount > 0)
            {
                var count = opts.DefaultPartitionCount;
                if ((count & (count - 1)) != 0)
                {
                    return new ConfigDiagnostic(
                        ConfigSeverity.Warning,
                        "DefaultPartitionCount",
                        $"Partition count {count} is not a power of 2. This may cause uneven distribution.",
                        $"Use {NextPowerOfTwo(count)} instead.");
                }
            }
            return null;
        }

        private static int NextPowerOfTwo(int v) { v--; v |= v >> 1; v |= v >> 2; v |= v >> 4; v |= v >> 8; v |= v >> 16; return v + 1; }
    }

    public static class ConfigValidatorExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("=== Config Validator Example ===\n");

            // ── 1. Create validator with rules ────────────────────────────────
            Console.WriteLine("--- Create Validator ---");
            var validator = new ConfigValidator()
                .AddRule(new RequiredFieldRule())
                .AddRule(new PowerOfTwoPartitionRule());

            Console.WriteLine("  Rules: RequiredFieldRule, PowerOfTwoPartitionRule\n");

            // ── 2. Validate a good config ─────────────────────────────────────
            Console.WriteLine("--- Validate Good Config ---");
            var goodOptions = new BeepStreamingOptions
            {
                NodeId = "prod-node-01",
                DefaultPartitionCount = 8,
                ChannelCapacity = 10000,
                ShutdownDrainTimeout = TimeSpan.FromSeconds(30)
            };

            var goodResult = validator.Validate(goodOptions);
            Console.WriteLine($"  Valid: {goodResult.IsValid}");
            Console.WriteLine($"  Diagnostics: {goodResult.Diagnostics.Count}\n");

            // ── 3. Validate a config with issues ──────────────────────────────
            Console.WriteLine("--- Validate Config With Issues ---");
            var badOptions = new BeepStreamingOptions
            {
                NodeId = "", // missing required
                DefaultPartitionCount = 6, // not power of 2
                ChannelCapacity = 10000
            };

            var badResult = validator.Validate(badOptions);
            Console.WriteLine($"  Valid: {badResult.IsValid}");
            Console.WriteLine($"  Diagnostics: {badResult.Diagnostics.Count}");
            foreach (var diag in badResult.Diagnostics)
            {
                Console.WriteLine($"    [{diag.Severity}] {diag.Field}: {diag.Message}");
                if (diag.SuggestedFix != null)
                    Console.WriteLine($"      Fix: {diag.SuggestedFix}");
            }
            Console.WriteLine();

            // ── 4. Validate from config file ──────────────────────────────────
            Console.WriteLine("--- Validate From File ---");
            try
            {
                var fileResult = await validator.ValidateFileAsync("single-node.properties");
                Console.WriteLine($"  single-node.properties: Valid={fileResult.IsValid}, " +
                                  $"Diagnostics={fileResult.Diagnostics.Count}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  File validation: {ex.Message} (expected if file not found)");
            }

            Console.WriteLine("\n=== Config Validator Example Complete ===");
        }
    }
}
