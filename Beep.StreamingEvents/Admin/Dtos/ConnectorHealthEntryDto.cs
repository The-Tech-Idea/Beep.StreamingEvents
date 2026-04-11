using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConnectorHealthEntryDto
{
    public string          Name                      { get; init; } = string.Empty;
    public string          Direction                 { get; init; } = string.Empty;
    public string          Status                    { get; init; } = string.Empty;
    public long            RecordsProcessed          { get; init; }
    public long            RecordsFailed             { get; init; }
    public int             ConsecutiveErrors         { get; init; }
    public DateTimeOffset? LastActivity              { get; init; }
    public string?         ErrorMessage              { get; init; }
    public bool            IsDegraded                { get; init; }
    public string?         LastDiagnosticCode        { get; init; }
    public string?         LastDiagnosticMessage     { get; init; }
    public DateTimeOffset? LastDiagnosticAt          { get; init; }
    public int             OffsetResumeFallbackCount { get; init; }
    public int?            LastAssignedPartition     { get; init; }
}
