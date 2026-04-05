using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record FunctionSummaryDto
{
    public string  Name              { get; init; } = string.Empty;
    public string  Type              { get; init; } = string.Empty;
    public string  Status            { get; init; } = string.Empty;
    public string  InputTopic        { get; init; } = string.Empty;
    public string  OutputTopic       { get; init; } = string.Empty;
    public int     Parallelism       { get; init; }
    public long    MessagesProcessed { get; init; }
    public long    ErrorCount        { get; init; }
    public DateTime DeployedAt       { get; init; }
}

public sealed record FunctionDetailDto
{
    public string   Name              { get; init; } = string.Empty;
    public string   Type              { get; init; } = string.Empty;
    public string   Status            { get; init; } = string.Empty;
    public string   InputTopic        { get; init; } = string.Empty;
    public string   OutputTopic       { get; init; } = string.Empty;
    public string?  DeadLetterTopic   { get; init; }
    public int      Parallelism       { get; init; }
    public string?  ClassName         { get; init; }
    public string?  Expression        { get; init; }
    public long     MessagesProcessed { get; init; }
    public long     ErrorCount        { get; init; }
    public string?  LastError         { get; init; }
    public DateTime DeployedAt        { get; init; }
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record DeployFunctionViewModel
{
    public string                     Name             { get; set; } = string.Empty;
    public string                     InputTopic       { get; set; } = string.Empty;
    public string                     OutputTopic      { get; set; } = string.Empty;
    public string?                    DeadLetterTopic  { get; set; }
    public string                     Type             { get; set; } = "Filter";
    public int                        Parallelism      { get; set; } = 1;
    public string?                    ClassName        { get; set; }
    public string?                    Expression       { get; set; }
    public string?                    KeyExpression    { get; set; }
    public string?                    AggregateExpression { get; set; }
    public WindowConfigDto?           Window           { get; set; }
    public JoinConfigDto?             Join             { get; set; }
    public int                        MaxRetries       { get; set; } = 3;
    public Dictionary<string, string> Properties       { get; set; } = new();
}

public sealed record WindowConfigDto
{
    public string    Type  { get; set; } = "Tumbling";
    public string    Size  { get; set; } = "00:05:00";
    public string?   Slide { get; set; }
    public string?   Gap   { get; set; }
    public string?   GracePeriod { get; set; }
}

public sealed record JoinConfigDto
{
    public string  RightTopic         { get; set; } = string.Empty;
    public string  Type               { get; set; } = "Inner";
    public string  Window             { get; set; } = "00:05:00";
    public string? LeftKeyExpression  { get; set; }
    public string? RightKeyExpression { get; set; }
}
