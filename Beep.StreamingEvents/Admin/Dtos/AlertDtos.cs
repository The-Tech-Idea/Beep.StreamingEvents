using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record AlertRuleDto
{
    public string         RuleId    { get; init; } = string.Empty;
    public string         Name      { get; init; } = string.Empty;
    public string         Metric    { get; init; } = string.Empty;  // e.g. "consumer.lag"
    public string         Operator  { get; init; } = string.Empty;  // "gt" | "lt" | "eq"
    public double         Threshold { get; init; }
    public string         Duration  { get; init; } = string.Empty;  // ISO 8601 e.g. "PT5M"
    public string         Severity  { get; init; } = string.Empty;  // "Info" | "Warning" | "Critical"
    public bool           IsMuted   { get; init; }
    public DateTimeOffset? LastFired { get; init; }
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record AlertRuleCreateViewModel
{
    public string Name      { get; set; } = string.Empty;
    public string Metric    { get; set; } = string.Empty;
    public string Operator  { get; set; } = "gt";
    public double Threshold { get; set; }
    public string Duration  { get; set; } = "PT5M";
    public string Severity  { get; set; } = "Warning";
}
