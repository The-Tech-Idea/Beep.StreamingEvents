using System;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>History entry for a fired alert.</summary>
public sealed record AlertHistoryEntry(
    string         RuleId,
    string         RuleName,
    string         Severity,
    double         ActualValue,
    double         Threshold,
    DateTimeOffset FiredAt,
    string         Detail);
