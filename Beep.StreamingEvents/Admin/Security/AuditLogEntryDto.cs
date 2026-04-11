using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed record AuditLogEntryDto
{
    public string         EntryId   { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; }
    public string         Principal { get; init; } = string.Empty;
    public string         Action    { get; init; } = string.Empty;
    public string         Resource  { get; init; } = string.Empty;
    public string?        Details   { get; init; }
    public string         Result    { get; init; } = "Success";
    public string?        Tenant    { get; init; }
    public string?        IpAddress { get; init; }
}
