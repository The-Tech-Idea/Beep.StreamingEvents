using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Query Engine DTOs ─────────────────────────────────────────────────────────

public sealed class ExecuteQueryViewModel
{
    public string Ql { get; set; } = string.Empty;
}

public sealed class QueryResultDto
{
    public List<string>                       ColumnNames  { get; set; } = new();
    public List<Dictionary<string, object?>>  Rows         { get; set; } = new();
    public string                             Mode         { get; set; } = "pull";
    public long                               ElapsedMs    { get; set; }
    public string?                            ErrorMessage { get; set; }
    public bool                               IsSuccess    => ErrorMessage is null;
}

public sealed class ContinuousQueryDto
{
    public string QueryId     { get; set; } = string.Empty;
    public string Name        { get; set; } = string.Empty;
    public string QueryText   { get; set; } = string.Empty;
    public string Kind        { get; set; } = string.Empty;
    public string? OutputTopic { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Status      { get; set; } = string.Empty;
}

public sealed class ExecutionPlanDto
{
    public List<PlanStepDto> Steps { get; set; } = new();
}

public sealed class PlanStepDto
{
    public int    Step        { get; set; }
    public string Operation   { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public double EstCost     { get; set; }
}
