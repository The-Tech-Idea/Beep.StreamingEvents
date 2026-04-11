using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record AlertRuleDto
{
    public string          RuleId    { get; init; } = string.Empty;
    public string          Name      { get; init; } = string.Empty;
    public string          Metric    { get; init; } = string.Empty;
    public string          Operator  { get; init; } = string.Empty;
    public double          Threshold { get; init; }
    public string          Duration  { get; init; } = string.Empty;
    public string          Severity  { get; init; } = string.Empty;
    public bool            IsMuted   { get; init; }
    public DateTimeOffset? LastFired { get; init; }
}
