namespace Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

/// <summary>Push payload for live storage migration progress updates.</summary>
public sealed record MigrationProgressViewModel
{
    public required string MigrationId     { get; init; }
    public required int    PercentComplete  { get; init; }
    public required string Status           { get; init; } // Running | Completed | Failed
    public          string? CurrentStep     { get; init; }
    public          string? ErrorMessage    { get; init; }
    public          DateTimeOffset At       { get; init; } = DateTimeOffset.UtcNow;
}
