using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>Aggregated health report across all deployed connector instances.</summary>
public sealed record ConnectorHealthReport(
    int                               TotalConnectors,
    int                               RunningConnectors,
    int                               FailedConnectors,
    int                               PausedConnectors,
    int                               DegradedConnectors,
    IReadOnlyList<ConnectorHealthEntry> Entries);
