using System;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TenantDto
{
    public string             TenantId                  { get; init; } = string.Empty;
    public string             Name                      { get; init; } = string.Empty;
    public string             Namespace                 { get; init; } = string.Empty;
    public bool               IsActive                  { get; init; }
    public int                AssignedTopicCount        { get; init; }
    public long               QuotaBytesPerSec          { get; init; }
    public long               CurrentUsageBytesPerSec   { get; init; }
    public string             Status                    { get; init; } = string.Empty;
    public string             Tier                      { get; init; } = string.Empty;
    public DateTimeOffset     RegisteredAt              { get; init; }
    public DateTimeOffset?    SuspendedAt               { get; init; }
    public string?            SuspensionReason          { get; init; }
    public TenantQuotaPolicy? Quota                     { get; init; }
}
