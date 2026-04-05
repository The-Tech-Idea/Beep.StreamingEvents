using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace TheTechIdea.Beep.StreamandEvents.RateLimiting;

// ── Quota Configuration ───────────────────────────────────────────────────────

public sealed class TenantQuota
{
    public string TenantId               { get; set; }
    public int?   MaxTopics              { get; set; }
    public int?   MaxPartitionsPerTopic  { get; set; }
    public long?  MaxStorageBytes        { get; set; }
    public int?   MaxMessagesPerSecond   { get; set; }
    public int?   MaxConsumerGroups      { get; set; }
    public QuotaEnforcement Enforcement  { get; set; } = QuotaEnforcement.Hard;
}

public enum QuotaEnforcement
{
    /// <summary>Log warning + emit alert, but still allow the operation.</summary>
    Soft,
    /// <summary>Reject the operation with <see cref="QuotaExceededException"/>.</summary>
    Hard
}

// ── Live Snapshot ─────────────────────────────────────────────────────────────

public sealed class TenantUsage
{
    public string TenantId                           { get; set; }
    public int    TopicCount                         { get; set; }
    public long   StorageBytes                       { get; set; }
    public double CurrentMessagesPerSecond           { get; set; }
    public int    ConsumerGroupCount                 { get; set; }
    public Dictionary<string, double> UsagePercentages { get; set; } = new();
}

// ── Quota Check Result ────────────────────────────────────────────────────────

public sealed class QuotaCheckResult
{
    public bool   Allowed    { get; set; }
    public string Resource   { get; set; }
    public string Message    { get; set; }
    public QuotaEnforcement Enforcement { get; set; }

    public static QuotaCheckResult Ok() => new() { Allowed = true };

    public static QuotaCheckResult Exceeded(string resource, string message, QuotaEnforcement enforcement) =>
        new() { Allowed = false, Resource = resource, Message = message, Enforcement = enforcement };
}

// ── Exception ─────────────────────────────────────────────────────────────────

public sealed class QuotaExceededException : Exception
{
    public string TenantId { get; }
    public string Resource { get; }

    public QuotaExceededException(string tenantId, string resource, string message)
        : base(message)
    {
        TenantId = tenantId;
        Resource = resource;
    }
}
