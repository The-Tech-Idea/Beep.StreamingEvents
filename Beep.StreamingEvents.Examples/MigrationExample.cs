// ============================================================================
// Example: Migration Assistant — Kafka to Beep Streaming
// ============================================================================
// Demonstrates the IMigrationAssistant workflow: Analyse → Plan → Execute
// for migrating topics, consumer groups, and data from Apache Kafka.
//
// Key classes: KafkaMigrationAssistant, IMigrationAssistant,
//              MigrationAnalysis, MigrationPlan, MigrationResult,
//              MigrationSourceConfig, MigrationPlanOptions, MigrationProgress
//
// Config file: migration.properties
// ============================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Migration;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class MigrationExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            Console.WriteLine("=== Migration Assistant Example ===\n");

            // ── 1. Create migration assistant ─────────────────────────────────
            Console.WriteLine("--- Create Migration Assistant ---");
            var migrator = new KafkaMigrationAssistant();
            Console.WriteLine($"  Source broker type: {migrator.SourceBrokerType}\n");

            // ── 2. Configure source ───────────────────────────────────────────
            Console.WriteLine("--- Source Configuration ---");
            var sourceConfig = new MigrationSourceConfig
            {
                BootstrapServers = "kafka-1:9092,kafka-2:9092,kafka-3:9092",
                Properties =
                {
                    ["security.protocol"] = "SASL_SSL",
                    ["sasl.mechanism"] = "PLAIN",
                    ["sasl.username"] = "migration-user",
                    ["group.id"] = "beep-migration"
                }
            };
            Console.WriteLine($"  Bootstrap: {sourceConfig.BootstrapServers}");
            Console.WriteLine($"  Protocol:  {sourceConfig.Properties["security.protocol"]}\n");

            // ── 3. Analyse source cluster ─────────────────────────────────────
            Console.WriteLine("--- Analyse Source Cluster ---");
            var analysis = await migrator.AnalyseAsync(sourceConfig);

            Console.WriteLine($"  Source:            {analysis.SourceBrokerType}");
            Console.WriteLine($"  Analysed at:       {analysis.AnalysedAt:O}");
            Console.WriteLine($"  Topics:            {analysis.Topics.Count}");
            Console.WriteLine($"  Consumer groups:   {analysis.ConsumerGroups.Count}");
            Console.WriteLine($"  Est. total msgs:   {analysis.EstimatedTotalMessages:N0}");

            if (analysis.Warnings.Count > 0)
            {
                Console.WriteLine("  Warnings:");
                foreach (var warn in analysis.Warnings)
                    Console.WriteLine($"    - {warn}");
            }

            Console.WriteLine("\n  Topics:");
            foreach (var topic in analysis.Topics)
            {
                Console.WriteLine($"    {topic.Name}: {topic.Partitions} partitions, " +
                                  $"{topic.MessageCount:N0} msgs, retention={topic.RetentionMs}ms");
            }

            Console.WriteLine("\n  Consumer Groups:");
            foreach (var group in analysis.ConsumerGroups)
            {
                Console.WriteLine($"    {group.GroupId}: topics=[{string.Join(", ", group.Topics)}], " +
                                  $"lag={group.TotalLag:N0}");
            }
            Console.WriteLine();

            // ── 4. Generate migration plan ────────────────────────────────────
            Console.WriteLine("--- Generate Migration Plan ---");
            var planOptions = new MigrationPlanOptions
            {
                TopicMapping = new Dictionary<string, string>
                {
                    ["kafka-orders"] = "orders",
                    ["kafka-payments"] = "payments",
                    ["kafka-notifications"] = "notifications"
                },
                ExcludeTopics = { "__consumer_offsets", "__transaction_state" },
                TransferData = true,
                MaxMessagesPerTopic = 100_000
            };

            var plan = migrator.GeneratePlan(analysis, planOptions);
            Console.WriteLine($"  Created at:  {plan.CreatedAt:O}");
            Console.WriteLine($"  Total steps: {plan.Steps.Count}");

            if (plan.PrerequisiteWarnings.Count > 0)
            {
                Console.WriteLine("  Prerequisites:");
                foreach (var prereq in plan.PrerequisiteWarnings)
                    Console.WriteLine($"    - {prereq}");
            }

            Console.WriteLine("\n  Steps:");
            foreach (var step in plan.Steps)
            {
                Console.WriteLine($"    {step.Order}. [{step.Kind}] {step.Description} " +
                                  $"({step.SourceTopic} → {step.TargetTopic}) [{step.Status}]");
            }
            Console.WriteLine();

            // ── 5. Execute migration with progress ────────────────────────────
            Console.WriteLine("--- Execute Migration ---");
            var progress = new Progress<MigrationProgress>(p =>
            {
                Console.WriteLine($"  [{p.CurrentStep}/{p.TotalSteps}] {p.StepDescription} " +
                                  $"(transferred: {p.MessagesTransferred:N0})");
            });

            var result = await migrator.ExecuteAsync(
                plan,
                coordinator.Broker,
                sourceConfig,
                progress);

            Console.WriteLine($"\n  Migration Result:");
            Console.WriteLine($"    Success:     {result.Success}");
            Console.WriteLine($"    Completed:   {result.StepsCompleted}");
            Console.WriteLine($"    Failed:      {result.StepsFailed}");
            Console.WriteLine($"    Skipped:     {result.StepsSkipped}");
            Console.WriteLine($"    Transferred: {result.MessagesTransferred:N0}");
            Console.WriteLine($"    Elapsed:     {result.Elapsed}");

            if (result.Steps != null)
            {
                Console.WriteLine("\n  Step Results:");
                foreach (var step in result.Steps)
                {
                    var statusIcon = step.Status switch
                    {
                        MigrationStepStatus.Completed => "OK",
                        MigrationStepStatus.Failed => "FAIL",
                        MigrationStepStatus.Skipped => "SKIP",
                        _ => step.Status.ToString()
                    };
                    Console.WriteLine($"    [{statusIcon}] {step.Description}");
                    if (step.ErrorMessage != null)
                        Console.WriteLine($"         Error: {step.ErrorMessage}");
                }
            }

            Console.WriteLine("\n=== Migration Assistant Example Complete ===");
        }
    }
}
