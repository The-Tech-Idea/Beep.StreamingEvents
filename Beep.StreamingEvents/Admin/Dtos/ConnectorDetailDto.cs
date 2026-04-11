using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConnectorDetailDto
{
    public string                                Type                      { get; init; } = string.Empty;
    public string                                Name                      { get; init; } = string.Empty;
    public string                                Direction                 { get; init; } = string.Empty;
    public string                                Topic                     { get; init; } = string.Empty;
    public string                                Status                    { get; init; } = string.Empty;
    public int                                   TaskCount                 { get; init; }
    public long                                  RecordsProcessed          { get; init; }
    public long                                  RecordsFailed             { get; init; }
    public string?                               ErrorMessage              { get; init; }
    public DateTimeOffset?                       StartedAt                 { get; init; }
    public DateTimeOffset?                       LastActivity              { get; init; }
    public bool                                  IsDegraded                { get; init; }
    public string?                               LastDiagnosticCode        { get; init; }
    public string?                               LastDiagnosticMessage     { get; init; }
    public DateTimeOffset?                       LastDiagnosticAt          { get; init; }
    public int                                   OffsetResumeFallbackCount { get; init; }
    public int?                                  LastAssignedPartition     { get; init; }
    public IReadOnlyDictionary<string, string>   Config                    { get; init; } = new Dictionary<string, string>();
}
