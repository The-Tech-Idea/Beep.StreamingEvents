// ============================================================================
// Example: Playground Mode — Zero-Config Demo Environment
// ============================================================================
// Demonstrates PlaygroundMode for quick local experimentation with auto-
// created demo topics and seed sample data.
//
// Key classes: PlaygroundMode, PlaygroundOptions
//
// Config file: playground.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Config;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class PlaygroundExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("=== Playground Mode Example ===\n");

            // ── 1. Default playground (zero-config) ───────────────────────────
            Console.WriteLine("--- Default Playground ---");
            await using var playground = new PlaygroundMode();
            await playground.StartAsync();

            Console.WriteLine($"  Node:  {playground.Node}");
            Console.WriteLine($"  Demo topics: {string.Join(", ", playground.DemoTopics)}\n");

            // ── 2. Custom playground options ──────────────────────────────────
            Console.WriteLine("--- Custom Playground ---");
            await using var custom = new PlaygroundMode();
            await custom.StartAsync(new PlaygroundOptions
            {
                InstanceId = "playground-demo",
                DemoTopics = new[] { "sensor-data", "user-events", "analytics" },
                SeedSampleData = true,
                SampleMessageCount = 25,
                AutoShutdownAfter = TimeSpan.FromMinutes(30)
            });

            Console.WriteLine($"  Instance:      playground-demo");
            Console.WriteLine($"  Demo topics:   {string.Join(", ", custom.DemoTopics)}");
            Console.WriteLine($"  Seeded:        25 sample messages per topic");
            Console.WriteLine($"  Auto-shutdown: 30 minutes\n");

            // ── 3. Inspect playground data ────────────────────────────────────
            Console.WriteLine("--- Inspect Data ---");
            Console.WriteLine("  Use BeepQL to query playground data:");
            Console.WriteLine("    SELECT * FROM sensor-data LIMIT 5");
            Console.WriteLine("    SELECT COUNT(*) FROM user-events");
            Console.WriteLine("    SELECT * FROM analytics EMIT CHANGES\n");

            Console.WriteLine("=== Playground Mode Example Complete ===");
        }
    }
}
