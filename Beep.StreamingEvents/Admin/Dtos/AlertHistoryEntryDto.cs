using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record AlertHistoryEntryDto
{
    public string         RuleId      { get; init; } = string.Empty;
    public string         RuleName    { get; init; } = string.Empty;
    public string         Severity    { get; init; } = string.Empty;
    public double         ActualValue { get; init; }
    public double         Threshold   { get; init; }
    public DateTimeOffset FiredAt     { get; init; }
    public string         Detail      { get; init; } = string.Empty;
}
