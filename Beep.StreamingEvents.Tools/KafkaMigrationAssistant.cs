using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Migration;

namespace TheTechIdea.Beep.StreamandEvents.Migration;

// ═══════════════════════════════════════════════════════════════════════════════
//  KafkaMigrationAssistant — analyse Kafka clusters and migrate to Beep.
//  NOTE: actual Kafka client integration would require Confluent.Kafka.
//  This implementation provides the framework; real connections need the driver.
// ═══════════════════════════════════════════════════════════════════════════════

public sealed class KafkaMigrationAssistant : IMigrationAssistant
{
    public string SourceBrokerType => "Kafka";

    public Task<MigrationAnalysis> AnalyseAsync(MigrationSourceConfig config, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(config?.BootstrapServers))
            throw new ArgumentException("BootstrapServers is required for Kafka analysis.");

        // Framework placeholder — real implementation would use AdminClient
        var analysis = new MigrationAnalysis
        {
            SourceBrokerType = SourceBrokerType,
            Topics = Array.Empty<SourceTopicInfo>(),
            ConsumerGroups = Array.Empty<SourceConsumerGroupInfo>(),
            Warnings = new[] { "Kafka client not connected. Install Confluent.Kafka and provide a real AdminClient for full analysis." }
        };

        return Task.FromResult(analysis);
    }

    public MigrationPlan GeneratePlan(MigrationAnalysis analysis, MigrationPlanOptions options = null)
    {
        options ??= new MigrationPlanOptions();
        var steps = new List<MigrationStep>();
        int order = 0;

        // Filter topics
        var topics = analysis.Topics.AsEnumerable();
        if (options.IncludeTopics?.Count > 0)
            topics = topics.Where(t => options.IncludeTopics.Contains(t.Name));
        topics = topics.Where(t => !options.ExcludeTopics.Contains(t.Name));

        foreach (var topic in topics)
        {
            var targetName = options.TopicMapping.TryGetValue(topic.Name, out var mapped) ? mapped : topic.Name;

            steps.Add(new MigrationStep
            {
                Order = ++order,
                Description = $"Create topic '{targetName}'",
                Kind = MigrationStepKind.CreateTopic,
                SourceTopic = topic.Name,
                TargetTopic = targetName
            });

            if (options.TransferData && topic.MessageCount > 0)
            {
                steps.Add(new MigrationStep
                {
                    Order = ++order,
                    Description = $"Transfer data from '{topic.Name}' → '{targetName}' ({topic.MessageCount} msg)",
                    Kind = MigrationStepKind.MigrateData,
                    SourceTopic = topic.Name,
                    TargetTopic = targetName
                });
            }
        }

        // Consumer group migration
        foreach (var cg in analysis.ConsumerGroups)
        {
            steps.Add(new MigrationStep
            {
                Order = ++order,
                Description = $"Migrate consumer group '{cg.GroupId}' (lag: {cg.TotalLag})",
                Kind = MigrationStepKind.MigrateConsumerGroup,
                SourceTopic = string.Join(",", cg.Topics)
            });
        }

        return new MigrationPlan
        {
            SourceBrokerType = SourceBrokerType,
            Steps = steps,
            PrerequisiteWarnings = analysis.Warnings.ToList()
        };
    }

    public async Task<MigrationResult> ExecuteAsync(
        MigrationPlan plan,
        IBrokerAdapter targetBroker,
        MigrationSourceConfig sourceConfig,
        IProgress<MigrationProgress> progress = null,
        CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int completed = 0, failed = 0, skipped = 0;
        long transferred = 0;

        for (int i = 0; i < plan.Steps.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var step = plan.Steps[i];
            step.Status = MigrationStepStatus.Running;
            progress?.Report(new MigrationProgress(i + 1, plan.Steps.Count, step.Description, transferred));

            try
            {
                switch (step.Kind)
                {
                    case MigrationStepKind.CreateTopic:
                        await targetBroker.EnsureTopicAsync(new TopicDescriptor { TopicName = step.TargetTopic }, ct).ConfigureAwait(false);
                        step.Status = MigrationStepStatus.Completed;
                        completed++;
                        break;

                    case MigrationStepKind.MigrateData:
                        // Framework placeholder — real implementation would consume from Kafka and publish to Beep
                        step.Status = MigrationStepStatus.Skipped;
                        step.ErrorMessage = "Data transfer requires Confluent.Kafka client. Topics were created.";
                        skipped++;
                        break;

                    case MigrationStepKind.MigrateConsumerGroup:
                        step.Status = MigrationStepStatus.Skipped;
                        step.ErrorMessage = "Consumer group migration requires source broker client.";
                        skipped++;
                        break;

                    default:
                        step.Status = MigrationStepStatus.Skipped;
                        skipped++;
                        break;
                }
            }
            catch (Exception ex)
            {
                step.Status = MigrationStepStatus.Failed;
                step.ErrorMessage = ex.Message;
                failed++;
            }
        }

        sw.Stop();
        return new MigrationResult
        {
            Success            = failed == 0,
            StepsCompleted     = completed,
            StepsFailed        = failed,
            StepsSkipped       = skipped,
            MessagesTransferred = transferred,
            Elapsed            = sw.Elapsed,
            Steps              = plan.Steps
        };
    }
}
