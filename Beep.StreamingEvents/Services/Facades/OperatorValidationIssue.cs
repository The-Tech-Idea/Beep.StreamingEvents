namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>A single field-level validation failure returned by an operator action.</summary>
public sealed record OperatorValidationIssue(string Field, string Message);
