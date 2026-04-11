using System;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// CLI-side tracking record for a tenant.  Held in <see cref="TenantLifecycleService"/>
/// so that suspended and retired tenants remain queryable even after the underlying
/// registry entry is removed.
/// </summary>
public sealed class TenantRecord
{
    public string            TenantId         { get; set; } = string.Empty;
    public string            TenantName       { get; set; } = string.Empty;
    /// <summary>"Active", "Suspended", or "Retired".</summary>
    public string            Status           { get; set; } = "Active";
    /// <summary>"Free", "Standard", or "Premium".</summary>
    public string            Tier             { get; set; } = "Standard";
    public DateTimeOffset    RegisteredAt     { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset?   SuspendedAt      { get; set; }
    public string?           SuspensionReason { get; set; }
    public TenantQuotaPolicy Quota            { get; set; } = TenantQuotaPolicy.Default;
}
