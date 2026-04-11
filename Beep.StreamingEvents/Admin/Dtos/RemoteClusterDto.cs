using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record RemoteClusterDto
{
    public string   ClusterId           { get; init; } = string.Empty;
    public string   Endpoint            { get; init; } = string.Empty;
    public string   Region              { get; init; } = string.Empty;
    public string   Role                { get; init; } = string.Empty;
    public string   HealthState         { get; init; } = string.Empty;
    public DateTime LastHeartbeat       { get; init; }
    public double?  LastRoundTripMs     { get; init; }
    public int      ConsecutiveFailures { get; init; }
}
