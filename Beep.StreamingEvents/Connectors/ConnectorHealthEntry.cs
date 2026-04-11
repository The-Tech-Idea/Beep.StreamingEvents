using System;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>Per-connector health snapshot within a <see cref="ConnectorHealthReport"/>.</summary>
public sealed record ConnectorHealthEntry(
    string          Name,
    string          Direction,
    ConnectorStatus Status,
    long            RecordsProcessed,
    long            RecordsFailed,
    int             ConsecutiveErrors,
    DateTimeOffset? LastActivity,
    string?         ErrorMessage,
    bool            IsDegraded,
    string?         LastDiagnosticCode,
    string?         LastDiagnosticMessage,
    DateTimeOffset? LastDiagnosticAt,
    int             OffsetResumeFallbackCount,
    int?            LastAssignedPartition);
