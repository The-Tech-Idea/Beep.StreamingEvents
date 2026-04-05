using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record ConnectorSummaryDto
{
    public string          Name              { get; init; } = string.Empty;
    public string          Type              { get; init; } = string.Empty;
    public string          Direction         { get; init; } = string.Empty;
    public string          Topic             { get; init; } = string.Empty;
    public string          Status            { get; init; } = string.Empty;
    public int             TaskCount         { get; init; }
    public long            RecordsProcessed  { get; init; }
    public long            RecordsFailed     { get; init; }
    public DateTimeOffset? StartedAt         { get; init; }
    public DateTimeOffset? LastActivity      { get; init; }
}

public sealed record ConnectorDetailDto
{
    public string                                     Name              { get; init; } = string.Empty;
    public string                                     Type              { get; init; } = string.Empty;
    public string                                     Direction         { get; init; } = string.Empty;
    public string                                     Topic             { get; init; } = string.Empty;
    public string                                     Status            { get; init; } = string.Empty;
    public int                                        TaskCount         { get; init; }
    public long                                       RecordsProcessed  { get; init; }
    public long                                       RecordsFailed     { get; init; }
    public string?                                    ErrorMessage      { get; init; }
    public DateTimeOffset?                            StartedAt         { get; init; }
    public DateTimeOffset?                            LastActivity      { get; init; }
    public IReadOnlyDictionary<string, string>        Config            { get; init; } = new Dictionary<string, string>();
}

public sealed record ConnectorTypeDto
{
    public string Name        { get; init; } = string.Empty;
    public string Direction   { get; init; } = string.Empty;
    public string? Description { get; init; }
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record CreateConnectorViewModel
{
    public string                          ConnectorName  { get; set; } = string.Empty;
    public string                          ConnectorClass { get; set; } = string.Empty;
    public string                          Topic          { get; set; } = string.Empty;
    public int                             TasksMax       { get; set; } = 1;
    public Dictionary<string, string>      Properties     { get; set; } = new();
}

// ── Connector health ──────────────────────────────────────────────────────────

public sealed record ConnectorHealthDto
{
    public int                                         TotalConnectors   { get; init; }
    public int                                         RunningConnectors { get; init; }
    public int                                         FailedConnectors  { get; init; }
    public int                                         PausedConnectors  { get; init; }
    public IReadOnlyList<ConnectorHealthEntryDto>       Entries           { get; init; } = [];
}

public sealed record ConnectorHealthEntryDto
{
    public string          Name              { get; init; } = string.Empty;
    public string          Direction         { get; init; } = string.Empty;
    public string          Status            { get; init; } = string.Empty;
    public long            RecordsProcessed  { get; init; }
    public long            RecordsFailed     { get; init; }
    public int             ConsecutiveErrors { get; init; }
    public DateTimeOffset? LastActivity      { get; init; }
    public string?         ErrorMessage      { get; init; }
}
