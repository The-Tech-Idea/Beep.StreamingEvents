namespace Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

/// <summary>Push payload for a DLQ depth alert.</summary>
public sealed record DlqAlertViewModel
{
    public required string        Topic              { get; init; }
    public required long          DlqDepth           { get; init; }
    public required bool          ThresholdExceeded  { get; init; }
    public          DateTimeOffset Timestamp         { get; init; } = DateTimeOffset.UtcNow;
}
