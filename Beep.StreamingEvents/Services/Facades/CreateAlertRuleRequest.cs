namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for creating a new alert rule.</summary>
public sealed record CreateAlertRuleRequest(
    string Name,
    string Metric,
    string Operator,
    double Threshold,
    string Duration,
    string Severity);
