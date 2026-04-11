using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ReplicationStatusDto
{
    public string   PolicyName         { get; init; } = string.Empty;
    public long     MessagesReplicated { get; init; }
    public long     Errors             { get; init; }
    public long     Skipped            { get; init; }
    public long     BytesReplicated    { get; init; }
    public double   ThroughputPerSec   { get; init; }
    public TimeSpan Uptime             { get; init; }
}
