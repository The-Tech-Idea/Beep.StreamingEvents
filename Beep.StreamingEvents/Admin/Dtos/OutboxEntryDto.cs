using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record OutboxEntryDto
{
    public string          EntryId      { get; init; } = string.Empty;
    public string          Topic        { get; init; } = string.Empty;
    public string?         Key          { get; init; }
    public string?         Payload      { get; init; }
    public DateTimeOffset  QueuedAt     { get; init; }
    public DateTimeOffset? ScheduledAt  { get; init; }
    public bool            Dispatched   { get; init; }
    public DateTimeOffset? DispatchedAt { get; init; }
    public int             RetryCount   { get; init; }
    public string          Status       { get; init; } = string.Empty;
}
