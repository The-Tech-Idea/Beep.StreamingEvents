namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Interim progress update emitted during a long-running operator action.</summary>
public sealed record OperatorProgressUpdate(
    string  Operation,
    string  Stage,
    string  Message,
    int?    StepIndex = null,
    int?    StepCount = null,
    double? Percent   = null,
    string? Note      = null);
