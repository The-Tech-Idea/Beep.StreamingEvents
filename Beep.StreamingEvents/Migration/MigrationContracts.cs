using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Migration;

// ═══════════════════════════════════════════════════════════════════════════════
//  Migration Contracts — interfaces, models, and enums used by the Admin
//  service and any broker-specific migration assistant implementation.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>Outcome of analysing a source broker for migration.</summary>
public sealed class MigrationAnalysis
{
    public string SourceBrokerType { get; init; }
    public DateTime AnalysedAt { get; init; } = DateTime.UtcNow;
    public IReadOnlyList<SourceTopicInfo> Topics { get; init; } = Array.Empty<SourceTopicInfo>();
    public IReadOnlyList<SourceConsumerGroupInfo> ConsumerGroups { get; init; } = Array.Empty<SourceConsumerGroupInfo>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    /// <summary>Estimated total messages across all topics.</summary>
    public long EstimatedTotalMessages => Topics.Sum(t => t.MessageCount);
}

public sealed class SourceTopicInfo
{
    public string Name { get; init; }
    public int Partitions { get; init; }
    public long MessageCount { get; init; }
    public long RetentionMs { get; init; }
    public Dictionary<string, string> Config { get; init; } = new();
}

public sealed class SourceConsumerGroupInfo
{
    public string GroupId { get; init; }
    public IReadOnlyList<string> Topics { get; init; } = Array.Empty<string>();
    public long TotalLag { get; init; }
}

/// <summary>A step-by-step plan for executing migration.</summary>
public sealed class MigrationPlan
{
    public string SourceBrokerType { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public IReadOnlyList<MigrationStep> Steps { get; init; } = Array.Empty<MigrationStep>();
    public IReadOnlyList<string> PrerequisiteWarnings { get; init; } = Array.Empty<string>();
}

public sealed class MigrationStep
{
    public int Order { get; init; }
    public string Description { get; init; }
    public MigrationStepKind Kind { get; init; }
    public string SourceTopic { get; init; }
    public string TargetTopic { get; init; }
    public MigrationStepStatus Status { get; set; } = MigrationStepStatus.Pending;
    public string ErrorMessage { get; set; }
}

public enum MigrationStepKind { CreateTopic, MigrateData, MigrateConsumerGroup, VerifyOffset, Cleanup }
public enum MigrationStepStatus { Pending, Running, Completed, Failed, Skipped }

/// <summary>Result of executing a migration plan.</summary>
public sealed class MigrationResult
{
    public bool Success { get; init; }
    public int StepsCompleted { get; init; }
    public int StepsFailed { get; init; }
    public int StepsSkipped { get; init; }
    public long MessagesTransferred { get; init; }
    public TimeSpan Elapsed { get; init; }
    public IReadOnlyList<MigrationStep> Steps { get; init; } = Array.Empty<MigrationStep>();
}

/// <summary>Interface for broker-specific migration assistants.</summary>
public interface IMigrationAssistant
{
    string SourceBrokerType { get; }

    /// <summary>Analyse the source broker to discover topics, consumer groups, and offsets.</summary>
    Task<MigrationAnalysis> AnalyseAsync(MigrationSourceConfig config, CancellationToken ct = default);

    /// <summary>Generate a migration plan from an analysis.</summary>
    MigrationPlan GeneratePlan(MigrationAnalysis analysis, MigrationPlanOptions options = null);

    /// <summary>Execute a migration plan, transferring data to the target Beep broker.</summary>
    Task<MigrationResult> ExecuteAsync(MigrationPlan plan, IBrokerAdapter targetBroker, MigrationSourceConfig sourceConfig,
        IProgress<MigrationProgress> progress = null, CancellationToken ct = default);
}

public sealed class MigrationSourceConfig
{
    public string BootstrapServers { get; set; }
    public string ConnectionString { get; set; }
    public Dictionary<string, string> Properties { get; set; } = new();
}

public sealed class MigrationPlanOptions
{
    /// <summary>Topic name mapping: source → target. Unmapped topics keep their name.</summary>
    public Dictionary<string, string> TopicMapping { get; set; } = new();

    /// <summary>Only migrate these topics. Null = all.</summary>
    public HashSet<string> IncludeTopics { get; set; }

    /// <summary>Skip these topics.</summary>
    public HashSet<string> ExcludeTopics { get; set; } = new();

    /// <summary>Transfer existing messages (not just structure).</summary>
    public bool TransferData { get; set; } = true;

    /// <summary>Max messages per topic to transfer. Null = all.</summary>
    public int? MaxMessagesPerTopic { get; set; }
}

public sealed record MigrationProgress(int CurrentStep, int TotalSteps, string StepDescription, long MessagesTransferred);
