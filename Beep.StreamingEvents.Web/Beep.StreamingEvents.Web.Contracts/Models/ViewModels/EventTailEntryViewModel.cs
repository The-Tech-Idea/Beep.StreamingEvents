namespace Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

/// <summary>A single event received on a topic/partition tail stream.</summary>
public sealed record EventTailEntryViewModel
{
    public required string  Topic     { get; init; }
    public required int     Partition { get; init; }
    public required long    Offset    { get; init; }
    public required string? Key       { get; init; }
    public required string? Value     { get; init; }
    public required IReadOnlyDictionary<string, string> Headers { get; init; }
    public required DateTimeOffset Timestamp { get; init; }
}
