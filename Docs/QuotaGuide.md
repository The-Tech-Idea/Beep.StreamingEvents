---
help_file: quota-enforcement.html
---

# Beep Streaming — Quota Enforcement Guide

> Authoritative source for `QuotaEnforcementService`, the `TenantQuota` model,
> soft vs. hard limit semantics, `QuotaCheckResult`, and the QUOTA-1 fix wiring
> in `TenantAwareBrokerAdapter`.

---

## 1. Overview

`QuotaEnforcementService` (in `RateLimiting/`) tracks per-tenant resource
consumption and enforces configurable limits. Two enforcement modes are
supported:

| Mode | Behaviour |
|------|-----------|
| `Soft` | Log warning, emit `OnSoftLimitBreached` event, but **allow** the operation |
| `Hard` | **Reject** the operation with `QuotaExceededException` |

---

## 2. TenantQuota Model

```csharp
public sealed class TenantQuota
{
    public string TenantId              { get; set; }   // required
    public int?   MaxTopics             { get; set; }   // null = unlimited
    public int?   MaxPartitionsPerTopic { get; set; }
    public long?  MaxStorageBytes       { get; set; }
    public int?   MaxMessagesPerSecond  { get; set; }
    public int?   MaxConsumerGroups     { get; set; }
    public QuotaEnforcement Enforcement { get; set; } = QuotaEnforcement.Hard;
}
```

---

## 3. QuotaCheckResult

```csharp
public sealed class QuotaCheckResult
{
    public bool             Allowed    { get; set; }
    public string           Resource   { get; set; }   // "topics" | "storage" | "mps" | "consumerGroups"
    public string           Message    { get; set; }   // human-readable description
    public QuotaEnforcement Enforcement { get; set; }

    // Factory methods
    public static QuotaCheckResult Ok();
    public static QuotaCheckResult Exceeded(string resource, string message, QuotaEnforcement enforcement);
}
```

---

## 4. QuotaEnforcementService API

### 4.1 Managing Quotas

```csharp
var service = host.Services.GetRequiredService<QuotaEnforcementService>();

// Set or overwrite a tenant quota
service.SetQuota(new TenantQuota
{
    TenantId             = "tenant-acme",
    MaxTopics            = 20,
    MaxStorageBytes      = 10L * 1024 * 1024 * 1024,  // 10 GB
    MaxMessagesPerSecond = 5_000,
    MaxConsumerGroups    = 10,
    Enforcement          = QuotaEnforcement.Hard
});

// Query
TenantQuota quota = service.GetQuota("tenant-acme");
bool removed      = service.RemoveQuota("tenant-acme");
IReadOnlyList<TenantQuota> all = service.ListQuotas();
```

### 4.2 Reporting Usage

```csharp
// Called by the cluster/admin service during state changes
service.ReportTopicCount("tenant-acme", 15);
service.ReportStorageBytes("tenant-acme", 4_200_000_000L);
service.ReportConsumerGroupCount("tenant-acme", 7);
service.RecordMessagePublished("tenant-acme");   // increments sliding-window counter
```

### 4.3 Checking Quotas

```csharp
// Before creating a new topic
QuotaCheckResult result = service.CheckTopicCreation("tenant-acme");
if (!result.Allowed)
{
    // result.Enforcement == Hard → throw QuotaExceededException
    // result.Enforcement == Soft → log and proceed
}

// Before publishing a message
QuotaCheckResult result = service.CheckPublish("tenant-acme", payloadBytes: 1024);
if (!result.Allowed && result.Enforcement == QuotaEnforcement.Hard)
    throw new QuotaExceededException(result.Resource, result.Message);
```

---

## 5. Soft-Limit Event

```csharp
service.OnSoftLimitBreached += (tenantId, resource, message) =>
{
    // Wire to alert manager or monitoring system
    alertManager.Fire(new Alert
    {
        Level   = AlertLevel.Warning,
        TenantId = tenantId,
        Message = $"Soft quota breached — {resource}: {message}"
    });
};
```

---

## 6. TenantUsage Snapshot

```csharp
TenantUsage usage = service.GetUsage("tenant-acme");

Console.WriteLine($"Topics: {usage.TopicCount}  ({usage.UsagePercentages["topics"]:F1}%)");
Console.WriteLine($"Storage: {usage.StorageBytes / 1e9:F2} GB  ({usage.UsagePercentages["storage"]:F1}%)");
Console.WriteLine($"Msg/s: {usage.CurrentMessagesPerSecond:F0}  ({usage.UsagePercentages["mps"]:F1}%)");
```

---

## 7. QUOTA-1 Fix

**Problem (pre-fix):** `TenantAwareBrokerAdapter.PublishAsync` only applied the
token-bucket rate limiter. The `QuotaEnforcementService.CheckPublish` call was
missing, so hard storage and message-rate quotas were never enforced even when
`QuotaEnforcementService` was injected.

**Fix:** `CheckPublish` is now called _before_ `AcquireAsync` in the publish
path of `TenantAwareBrokerAdapter`:

```csharp
// QUOTA-1: enforce publish quota before forwarding  (TenantAwareBrokerAdapter.cs)
if (_quotaService is not null)
{
    var quotaResult = _quotaService.CheckPublish(tenantId, request.PayloadBytes?.Length ?? 0);
    if (!quotaResult.Allowed)
    {
        if (quotaResult.Enforcement == QuotaEnforcement.Hard)
            throw new QuotaExceededException(tenantId, quotaResult.Resource, quotaResult.Message);
        _logger?.LogWarning("Soft quota breached for tenant '{TenantId}': {Msg}",
            tenantId, quotaResult.Message);
    }
}

// Then rate limiter
await (await GetOrCreateRateLimiterAsync(tenantId, ct)).AcquireAsync(ct);
```

---

## 8. Exception

```csharp
public sealed class QuotaExceededException : Exception
{
    public string TenantId { get; }   // tenant that breached the limit
    public string Resource { get; }   // "topics" | "storage" | "mps" | "consumerGroups"
}
```
