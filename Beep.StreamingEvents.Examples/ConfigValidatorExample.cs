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

    /// <summary>Errors when tiered storage is enabled without a positive warm threshold.</summary>
    public sealed class TierWarmThresholdRule : IConfigRule
    {
        public ConfigDiagnostic Evaluate(object config)
        {
            if (config is BeepStreamingOptions opts
                && opts.TieredStorage is { Enabled: true } tiered)
            {
                if (tiered.WarmAgeThresholdMs is null || tiered.WarmAgeThresholdMs <= 0)
                {
                    return new ConfigDiagnostic(
                        ConfigSeverity.Error,
                        "TieredStorage.WarmAgeThresholdMs",
                        "Tiered storage requires a positive warm-age threshold in milliseconds.",
                        "Set TieredStorage.WarmAgeThresholdMs to a value greater than zero.");
                }
            }
            return null!;
        }
    }

    public static class ConfigValidatorExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("=== Config Validator Example ===\n");

            // ── 1. Create validator with rules ────────────────────────────────
            Console.WriteLine("--- Create Validator ---");
            var validator = new ConfigValidator()
                .AddRule(new TierWarmThresholdRule());

            Console.WriteLine("  Rules: built-in required InstanceId check, TierWarmThresholdRule\n");

            // ── 2. Validate a good config ─────────────────────────────────────
            Console.WriteLine("--- Validate Good Config ---");
            var goodOptions = new BeepStreamingOptions
            {
                InstanceId = "prod-node-01",
                TieredStorage = new TieredStorageOptions
                {
                    Enabled = true,
                    ObjectStoreBasePath = "./tiered",
                    WarmAgeThresholdMs = 3_600_000
                }
            };

            var goodResult = validator.Validate(goodOptions);
            Console.WriteLine($"  Valid: {goodResult.IsValid}");
            Console.WriteLine($"  Diagnostics: {goodResult.Diagnostics.Count}\n");

            // ── 3. Validate a config with issues ──────────────────────────────
            Console.WriteLine("--- Validate Config With Issues ---");
            var badOptions = new BeepStreamingOptions
            {
                InstanceId = "", // missing required
                TieredStorage = new TieredStorageOptions
                {
                    Enabled = true,
                    ObjectStoreBasePath = "./tiered",
                    WarmAgeThresholdMs = 0
                }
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
                var fileResult = await validator.ValidateFileAsync("single-node.json");
                Console.WriteLine($"  single-node.json: Valid={fileResult.IsValid}, " +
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
