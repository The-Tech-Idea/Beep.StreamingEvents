// ============================================================================
// Example: Schema Linter — CI/Dev-Time Topic and Schema Validation
// ============================================================================
// Demonstrates validating topic descriptors and schemas using StreamSchemaLinter
// and the coordinator's ValidateTopics() extension. Useful for CI gates to catch
// naming violations, missing owners, and backward-incompatible schema changes.
//
// Key classes: StreamSchemaLinter, TopicDescriptor, StreamLintResult,
//              coordinator.ValidateTopics()
// ============================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class SchemaLinterExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            Console.WriteLine("=== Stream Schema Linter ===\n");

            // ── 1. Create a linter with a schema registry for compatibility checks ─
            var schemaRegistry = new InMemorySchemaRegistry();

            // Pre-register an existing schema version
            await schemaRegistry.RegisterAsync(new SchemaRegistryEntry
            {
                EventType = "orders.order.placed.v1",
                Version = 1,
                SchemaJson = """
                {
                  "type": "object",
                  "properties": {
                    "OrderId": { "type": "string" },
                    "Amount": { "type": "number" },
                    "CustomerId": { "type": "string" }
                  },
                  "required": ["OrderId", "Amount"]
                }
                """
            });

            var linter = new StreamSchemaLinter(schemaRegistry);

            // ── 2. Define topic descriptors (some valid, some invalid) ────────

            var descriptors = new List<TopicDescriptor>
            {
                // Valid topic — follows all conventions
                new TopicDescriptor
                {
                    Domain = "orders",
                    Aggregate = "order",
                    EventName = "placed",
                    SchemaMajorVersion = 1,
                    PartitionCount = 6,
                    OwnerService = "order-service"
                },

                // Invalid: bad naming pattern (missing version segment)
                new TopicDescriptor
                {
                    TopicName = "orders.placed",
                    SchemaMajorVersion = 1,
                    PartitionCount = 3,
                    OwnerService = "order-service"
                },

                // Warning: missing owner
                new TopicDescriptor
                {
                    Domain = "inventory",
                    Aggregate = "item",
                    EventName = "reserved",
                    SchemaMajorVersion = 1,
                    PartitionCount = 4
                    // OwnerService intentionally omitted
                },

                // Invalid: zero partitions
                new TopicDescriptor
                {
                    Domain = "payments",
                    Aggregate = "charge",
                    EventName = "completed",
                    SchemaMajorVersion = 1,
                    PartitionCount = 0,
                    OwnerService = "payment-service"
                },

                // Invalid: zero schema version
                new TopicDescriptor
                {
                    Domain = "shipping",
                    Aggregate = "shipment",
                    EventName = "dispatched",
                    SchemaMajorVersion = 0,
                    PartitionCount = 2,
                    OwnerService = "shipping-service"
                }
            };

            // ── 3. Run the linter via coordinator extension ───────────────────

            Console.WriteLine("Running ValidateTopics() via coordinator...\n");

            IReadOnlyList<StreamLintResult> results = coordinator.ValidateTopics(linter, descriptors);

            // ── 4. Display results ────────────────────────────────────────────

            int errors = 0, warnings = 0;

            foreach (var result in results)
            {
                string icon = result.Severity == LintSeverity.Error ? "ERROR" : "WARN ";
                Console.WriteLine($"  [{icon}] {result.Code}: {result.Message}");
                Console.WriteLine($"         Topic: {result.Target ?? "(no topic)"}");

                if (result.Severity == LintSeverity.Error) errors++;
                else warnings++;
            }

            Console.WriteLine($"\nSummary: {errors} errors, {warnings} warnings out of {descriptors.Count} topics.");

            if (errors > 0)
                Console.WriteLine("CI GATE: BLOCKED — resolve all errors before merging.");
            else
                Console.WriteLine("CI GATE: PASSED — no errors detected.");

            // ── 5. Lint individual topics for detailed checks ─────────────────

            Console.WriteLine("\n=== Individual Topic Lint ===");
            var validTopic = descriptors[0];
            var topicResults = linter.LintTopic(validTopic);
            Console.WriteLine($"  '{validTopic.ResolvedTopicName}': {topicResults.Count} findings");

            // ── 6. Schema compatibility check ─────────────────────────────────

            Console.WriteLine("\n=== Schema Compatibility Check ===");

            // A backward-compatible schema change (adding optional field)
            var compatibleSchema = """
                {
                  "type": "object",
                  "properties": {
                    "OrderId": { "type": "string" },
                    "Amount": { "type": "number" },
                    "CustomerId": { "type": "string" },
                    "Notes": { "type": "string" }
                  },
                  "required": ["OrderId", "Amount"]
                }
                """;

            var schemaResults = await linter.LintSchemaAsync(
                "orders.order.placed.v1",
                "orders.order.placed.v1-proposed",
                compatibleSchema);

            Console.WriteLine($"  Compatible schema change: {schemaResults.Count} findings");
            foreach (var r in schemaResults)
                Console.WriteLine($"    [{r.Severity}] {r.Code}: {r.Message}");

            Console.WriteLine("\nSchema linter demonstration complete.");
        }
    }
}
