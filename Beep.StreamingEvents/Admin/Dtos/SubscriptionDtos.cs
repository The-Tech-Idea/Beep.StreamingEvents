using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record SubscriptionSummaryDto
{
    public string             Topic            { get; init; } = string.Empty;
    public string             SubscriptionName { get; init; } = string.Empty;
    public string             Type             { get; init; } = string.Empty; // Exclusive | Shared | Failover | KeyShared | ConsumerGroup
    public int                ConsumerCount    { get; init; }
    public string             State            { get; init; } = string.Empty; // Active | Idle | Failover
}

public sealed record SubscriptionDetailDto
{
    public string                              Topic            { get; init; } = string.Empty;
    public string                              SubscriptionName { get; init; } = string.Empty;
    public string                              Type             { get; init; } = string.Empty;
    public int                                 ConsumerCount    { get; init; }
    public string                              State            { get; init; } = string.Empty;
    public string?                             ActiveConsumer   { get; init; }
    public IReadOnlyList<string>               Standbys         { get; init; } = [];
    public IReadOnlyDictionary<string, int>?   BucketAssignments { get; init; } // consumerId → bucket count (KeyShared)
    public DateTime?                           CreatedAt        { get; init; }
}

public sealed record SubscriptionConsumerDto
{
    public string    ConsumerId    { get; init; } = string.Empty;
    public string    Role          { get; init; } = string.Empty; // Active | Standby | Shared
    public DateTime  JoinedAt      { get; init; }
    public int       BucketCount   { get; init; } // KeyShared only
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record CreateSubscriptionViewModel
{
    public string             Topic            { get; set; } = string.Empty;
    public string             SubscriptionName { get; set; } = string.Empty;
    public SubscriptionType   Type             { get; set; } = SubscriptionType.Shared;
    public int                KeySharedBuckets { get; set; } = 256;
}
