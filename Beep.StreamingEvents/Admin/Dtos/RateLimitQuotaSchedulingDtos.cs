using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Rate Limiting DTOs ────────────────────────────────────────────────────────

public sealed class RateLimitConfigDto
{
    public string ClientId              { get; set; }
    public string Topic                 { get; set; }
    public int?   MaxMessagesPerSecond  { get; set; }
    public long?  MaxBytesPerSecond     { get; set; }
    public double BurstMultiplier       { get; set; } = 1.5;
    public int    WindowSizeSeconds     { get; set; } = 1;
}

public sealed class SetRateLimitViewModel
{
    public string ClientId              { get; set; }
    public string Topic                 { get; set; } = "*";
    public int?   MaxMessagesPerSecond  { get; set; }
    public long?  MaxBytesPerSecond     { get; set; }
    public double BurstMultiplier       { get; set; } = 1.5;
    public int    WindowSizeSeconds     { get; set; } = 1;
}

// ── Quota DTOs ────────────────────────────────────────────────────────────────

public sealed class TenantQuotaDto
{
    public string TenantId               { get; set; }
    public int?   MaxTopics              { get; set; }
    public int?   MaxPartitionsPerTopic  { get; set; }
    public long?  MaxStorageBytes        { get; set; }
    public int?   MaxMessagesPerSecond   { get; set; }
    public int?   MaxConsumerGroups      { get; set; }
    public string Enforcement            { get; set; }
}

public sealed class SetTenantQuotaViewModel
{
    public string TenantId               { get; set; }
    public int?   MaxTopics              { get; set; }
    public int?   MaxPartitionsPerTopic  { get; set; }
    public long?  MaxStorageBytes        { get; set; }
    public int?   MaxMessagesPerSecond   { get; set; }
    public int?   MaxConsumerGroups      { get; set; }
    public string Enforcement            { get; set; } = "Hard";
}

public sealed class TenantUsageDto
{
    public string TenantId                           { get; set; }
    public int    TopicCount                         { get; set; }
    public long   StorageBytes                       { get; set; }
    public double CurrentMessagesPerSecond           { get; set; }
    public int    ConsumerGroupCount                 { get; set; }
    public Dictionary<string, double> UsagePercentages { get; set; } = new();
}

// ── Scheduling DTOs ───────────────────────────────────────────────────────────

public sealed class ScheduledMessageDto
{
    public string         ScheduleId  { get; set; }
    public string         Topic       { get; set; }
    public string         EventId     { get; set; }
    public DateTimeOffset DeliverAt   { get; set; }
    public DateTimeOffset CreatedAt   { get; set; }
    public string         Status      { get; set; }
    public string         PartitionKey { get; set; }
}
