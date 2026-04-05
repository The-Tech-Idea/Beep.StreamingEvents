namespace Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

/// <summary>Push payload for a schema compatibility violation alert.</summary>
public sealed record SchemaCompatAlertViewModel
{
    public required string Subject          { get; init; }
    public required int    Version          { get; init; }
    public required string CompatibilityLevel { get; init; }
    public required string ViolatedRule     { get; init; }
    public          DateTimeOffset At       { get; init; } = DateTimeOffset.UtcNow;
}
