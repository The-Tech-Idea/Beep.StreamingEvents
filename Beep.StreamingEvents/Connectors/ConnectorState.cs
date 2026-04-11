using System;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>
/// Runtime state snapshot for a deployed connector instance.
/// </summary>
public sealed class ConnectorState
{
    public string           Name                      { get; set; } = string.Empty;
    public string           Type                      { get; set; } = string.Empty;
    /// <summary>"Source" or "Sink".</summary>
    public string           Direction                 { get; set; } = string.Empty;
    public string           Topic                     { get; set; } = string.Empty;
    public ConnectorStatus  Status                    { get; set; }
    public int              TaskCount                 { get; set; }
    public string           ErrorMessage              { get; set; }
    public DateTimeOffset?  LastActivity              { get; set; }
    public long             RecordsProcessed          { get; set; }
    public long             RecordsFailed             { get; set; }
    public DateTimeOffset?  StartedAt                 { get; set; }
    public bool             IsDegraded                { get; set; }
    public string?          LastDiagnosticCode        { get; set; }
    public string?          LastDiagnosticMessage     { get; set; }
    public DateTimeOffset?  LastDiagnosticAt          { get; set; }
    public int              OffsetResumeFallbackCount  { get; set; }
    public int?             LastAssignedPartition     { get; set; }
}
