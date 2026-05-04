using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed record AuditLogFilter
{
    public string?         Principal { get; set; }
    public string?         Action    { get; set; }
    public string?         Resource  { get; set; }
    public string?         Result    { get; set; }
    public DateTimeOffset? From      { get; set; }
    public DateTimeOffset? To        { get; set; }
}
