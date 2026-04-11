using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record DlqEntryDto
{
    public string          EntryId           { get; init; } = string.Empty;
    public string          Topic             { get; init; } = string.Empty;
    public string          Payload           { get; init; } = string.Empty;
    public string          ErrorMessage      { get; init; } = string.Empty;
    public DateTimeOffset  EnqueuedAt        { get; init; }
    public int             RetryCount        { get; init; }
    public int             OriginalPartition { get; init; }
    public long            OriginalOffset    { get; init; }
    public string?         ErrorType         { get; init; }
    public DateTimeOffset? LastAttemptAt     { get; init; }
}
