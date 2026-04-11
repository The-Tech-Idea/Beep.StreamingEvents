using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConnectorSummaryDto
{
    public string          Name             { get; init; } = string.Empty;
    public string          Type             { get; init; } = string.Empty;
    public string          Direction        { get; init; } = string.Empty;
    public string          Topic            { get; init; } = string.Empty;
    public string          Status           { get; init; } = string.Empty;
    public int             TaskCount        { get; init; }
    public long            RecordsProcessed { get; init; }
    public long            RecordsFailed    { get; init; }
    public DateTimeOffset? StartedAt        { get; init; }
    public DateTimeOffset? LastActivity     { get; init; }
}
