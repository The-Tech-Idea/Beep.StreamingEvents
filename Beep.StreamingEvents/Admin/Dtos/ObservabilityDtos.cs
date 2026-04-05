using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ═══════════════════════════════════════════════════════════════════════════════
//  Phase 12 – Observability, Testing & DX DTOs
// ═══════════════════════════════════════════════════════════════════════════════

// ── Metric History ────────────────────────────────────────────────────────────

public sealed record MetricHistoryQueryDto
{
    public string         MetricName { get; set; } = string.Empty;
    public DateTimeOffset From       { get; set; }
    public DateTimeOffset To         { get; set; }
    public string         Resolution { get; set; } = "raw"; // raw | 5min | hour | day
}

public sealed record MetricHistoryDto
{
    public string                              MetricName { get; init; } = string.Empty;
    public string                              Resolution { get; init; } = string.Empty;
    public IReadOnlyList<MetricDataPointDto>    Points     { get; init; } = [];
}

// ── Lineage ───────────────────────────────────────────────────────────────────

public sealed record LineageNodeDto
{
    public string                              Id       { get; init; } = string.Empty;
    public string                              Name     { get; init; } = string.Empty;
    public string                              Kind     { get; init; } = string.Empty; // Topic, Producer, Consumer, Function, etc.
    public IReadOnlyDictionary<string, string>  Metadata { get; init; } = new Dictionary<string, string>();
}

public sealed record LineageEdgeDto
{
    public string SourceId { get; init; } = string.Empty;
    public string TargetId { get; init; } = string.Empty;
    public string Label    { get; init; } = string.Empty;
}

public sealed record LineageGraphDto
{
    public IReadOnlyList<LineageNodeDto> Nodes { get; init; } = [];
    public IReadOnlyList<LineageEdgeDto> Edges { get; init; } = [];
}

public sealed record LineageMermaidDto
{
    public string Mermaid { get; init; } = string.Empty;
}

// ── Alert History ─────────────────────────────────────────────────────────────

public sealed record AlertHistoryEntryDto
{
    public string         RuleId    { get; init; } = string.Empty;
    public string         RuleName  { get; init; } = string.Empty;
    public string         Severity  { get; init; } = string.Empty;
    public double         ActualValue { get; init; }
    public double         Threshold { get; init; }
    public DateTimeOffset FiredAt   { get; init; }
    public string         Detail    { get; init; } = string.Empty;
}

// ── Playground ────────────────────────────────────────────────────────────────

public sealed record PlaygroundStatusDto
{
    public bool                    IsRunning  { get; init; }
    public string                  InstanceId { get; init; } = string.Empty;
    public IReadOnlyList<string>   DemoTopics { get; init; } = [];
}

public sealed record PlaygroundStartViewModel
{
    public string[]  DemoTopics          { get; set; }
    public bool      SeedSampleData      { get; set; } = true;
    public int       SampleMessageCount  { get; set; } = 10;
    public int?      AutoShutdownSeconds { get; set; }
}

// ── Config Validation ─────────────────────────────────────────────────────────

public sealed record ConfigValidationRequestDto
{
    public string ConfigJson { get; set; } = string.Empty;
}

public sealed record ConfigDiagnosticDto
{
    public string Severity     { get; init; } = string.Empty; // Info, Warning, Error
    public string Field        { get; init; } = string.Empty;
    public string Message      { get; init; } = string.Empty;
    public string SuggestedFix { get; init; } = string.Empty;
}

public sealed record ConfigValidationResultDto
{
    public bool                                 IsValid     { get; init; }
    public IReadOnlyList<ConfigDiagnosticDto>    Diagnostics { get; init; } = [];
}

// ── Migration ─────────────────────────────────────────────────────────────────

public sealed record MigrationAnalyseViewModel
{
    public string                              SourceBrokerType  { get; set; } = "Kafka";
    public string                              BootstrapServers  { get; set; } = string.Empty;
    public Dictionary<string, string>           Properties        { get; set; } = new();
}

public sealed record MigrationAnalysisDto
{
    public string                          SourceBrokerType     { get; init; } = string.Empty;
    public DateTimeOffset                  AnalysedAt           { get; init; }
    public int                             TopicCount           { get; init; }
    public int                             ConsumerGroupCount   { get; init; }
    public long                            EstimatedMessages    { get; init; }
    public IReadOnlyList<string>           Warnings             { get; init; } = [];
}

public sealed record MigrationPlanDto
{
    public string                                  SourceBrokerType { get; init; } = string.Empty;
    public IReadOnlyList<MigrationStepDto>          Steps            { get; init; } = [];
    public IReadOnlyList<string>                    Warnings         { get; init; } = [];
}

public sealed record MigrationStepDto
{
    public int    Order       { get; init; }
    public string Description { get; init; } = string.Empty;
    public string Kind        { get; init; } = string.Empty; // CreateTopic, MigrateData, etc.
    public string Status      { get; init; } = string.Empty; // Pending, Running, Completed, Failed, Skipped
}

public sealed record MigrationResultDto
{
    public bool                             Success             { get; init; }
    public int                              StepsCompleted      { get; init; }
    public int                              StepsFailed         { get; init; }
    public int                              StepsSkipped        { get; init; }
    public long                             MessagesTransferred { get; init; }
    public double                           ElapsedMs           { get; init; }
    public IReadOnlyList<MigrationStepDto>  Steps               { get; init; } = [];
}
