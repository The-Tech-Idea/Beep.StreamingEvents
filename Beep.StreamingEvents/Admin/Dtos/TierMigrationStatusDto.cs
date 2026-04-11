using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TierMigrationStatusDto
{
    public bool            IsRunning             { get; init; }
    public long            TotalSegmentsMigrated { get; init; }
    public long            TotalBytesMigrated    { get; init; }
    public long            TotalCyclesRun        { get; init; }
    public DateTimeOffset? LastCycleAt           { get; init; }
    public string?         CurrentTopic          { get; init; }
    public string?         CurrentTier           { get; init; }
}
