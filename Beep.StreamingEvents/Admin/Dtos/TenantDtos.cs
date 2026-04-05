using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record TenantDto
{
    public string TenantId               { get; init; } = string.Empty;
    public string Name                   { get; init; } = string.Empty;
    public string Namespace              { get; init; } = string.Empty;
    public bool   IsActive               { get; init; }
    public int    AssignedTopicCount     { get; init; }
    public long   QuotaBytesPerSec       { get; init; }
    public long   CurrentUsageBytesPerSec{ get; init; }

    // ── Enriched fields (populated by GetTenantDetailAsync / lifecycle-aware paths) ──
    public string            Status           { get; init; } = string.Empty;
    public string            Tier             { get; init; } = string.Empty;
    public DateTimeOffset    RegisteredAt     { get; init; }
    public DateTimeOffset?   SuspendedAt      { get; init; }
    public string?           SuspensionReason { get; init; }
    public TenantQuotaPolicy? Quota           { get; init; }
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record TenantCreateViewModel
{
    public string                TenantId                  { get; set; } = string.Empty;
    public string                Name                      { get; set; } = string.Empty;
    public string                Namespace                 { get; set; } = string.Empty;
    public List<string>          AllowedTopics             { get; set; } = [];
    public int?                  MaxPublishRatePerSecond    { get; set; }
    public int?                  MaxConsumeRatePerSecond    { get; set; }
    public int?                  MaxTopicsAllowed           { get; set; }
    public int?                  MaxConcurrentConsumers     { get; set; }
    public int?                  MaxChannelCapacityPerTopic { get; set; }
    public long?                 MessageSizeLimitBytes      { get; set; }
}
