using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConnectorHealthDto
{
    public int                                    TotalConnectors    { get; init; }
    public int                                    RunningConnectors  { get; init; }
    public int                                    FailedConnectors   { get; init; }
    public int                                    PausedConnectors   { get; init; }
    public int                                    DegradedConnectors { get; init; }
    public IReadOnlyList<ConnectorHealthEntryDto> Entries            { get; init; } = [];
}
