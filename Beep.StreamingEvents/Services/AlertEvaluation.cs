using System;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>Result of a single alert evaluation cycle.</summary>
public sealed record AlertEvaluation(
    string         RuleId,
    string         RuleName,
    bool           Fired,
    DateTimeOffset EvaluatedAt,
    double         ActualValue,
    double         Threshold);
