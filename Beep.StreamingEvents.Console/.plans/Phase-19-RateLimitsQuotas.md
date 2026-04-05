# Phase 19 — Rate Limits, Quotas & Scheduling (R3)

**Goal**: Configure per-client rate limits, per-tenant quotas with enforcement, and manage
delayed/scheduled message delivery from the CLI.

**Estimated effort**: 3 days
**Prerequisite**: Phase 0 (DI), Phase 9 (tenants). `IStreamingAdminService` RateLimit/Quota/Schedule
methods must be available in the engine.

---

## R3 Service Methods Used

From `IStreamingAdminService`:
```csharp
// Rate Limiting
GetRateLimitAsync(string clientId, string topic)         → RateLimitConfigDto
SetRateLimitAsync(SetRateLimitViewModel)                 → RateLimitConfigDto
RemoveRateLimitAsync(string clientId, string topic)      → bool
// Quotas
GetTenantQuotaAsync(string tenantId)                     → TenantQuotaDto
SetTenantQuotaAsync(SetTenantQuotaViewModel)             → TenantQuotaDto
GetTenantUsageAsync(string tenantId)                     → TenantUsageDto
// Scheduling
ListScheduledMessagesAsync(string topic)                 → IReadOnlyList<ScheduledMessageDto>
CancelScheduledMessageAsync(string scheduleId)           → bool
```

---

## Command Tree

### Rate Limits (`ratelimit`)
```
beep-stream ratelimit get    <clientId> <topic>       Show rate limit config
beep-stream ratelimit set    <clientId> <topic> [options]  Set rate limit
    --max-mps <n>  --max-bps <n>  --burst <multiplier>
beep-stream ratelimit remove <clientId> <topic>  [--confirm]
```

### Quotas (`quota`)
```
beep-stream quota get   <tenantId>                    Show tenant quota config
beep-stream quota set   <tenantId> [options]          Set/update quota
    --max-topics <n>  --max-partitions <n>  --max-storage <bytes>
    --max-mps <n>  --max-consumer-groups <n>  --enforcement <Enforce|WarnOnly>
beep-stream quota usage <tenantId>                    Current usage vs quota limits
```

### Scheduling (`schedule`)
```
beep-stream schedule list   <topic>                   Pending scheduled messages
beep-stream schedule cancel <scheduleId>  [--confirm] Cancel a scheduled delivery
```

REPL aliases: `ratelimit get <cid> <topic>`, `quota usage <tid>`, `schedule list <topic>`, etc.

---

## Command Details

### `ratelimit get <clientId> <topic>`

```
Rate Limit — client: payment-svc  topic: orders.created
┌──────────────────────────┬──────────┐
│ Setting                  │ Value    │
├──────────────────────────┼──────────┤
│ Max Messages/sec         │ 1000     │
│ Max Bytes/sec            │ 10 MB    │
│ Burst Multiplier         │ 2.0×     │
│ Window (seconds)         │ 1        │
└──────────────────────────┴──────────┘
```

### `quota usage <tenantId>`

```
Tenant Quota Usage — acme
┌────────────────────────┬───────────┬───────────┬──────────┐
│ Resource               │ Limit     │ Used      │ Usage %  │
├────────────────────────┼───────────┼───────────┼──────────┤
│ Topics                 │ 50        │ 12        │ 24% ✓    │
│ Partitions / topic     │ 32        │ 8 (max)   │ 25% ✓    │
│ Storage                │ 10 GB     │ 2.4 GB    │ 24% ✓    │
│ Messages/sec           │ 5000      │ 1,240     │ 25% ✓    │
│ Consumer Groups        │ 20        │ 4         │ 20% ✓    │
└────────────────────────┴───────────┴───────────┴──────────┘
Enforcement: Enforce
```

### `schedule list <topic>`

```
Scheduled Messages — orders.created (3 pending)
┌──────────────────┬──────────────┬──────────────────────┬──────────────────────┬──────────┐
│ Schedule ID      │ Event ID     │ Deliver At           │ Created At           │ Status   │
├──────────────────┼──────────────┼──────────────────────┼──────────────────────┼──────────┤
│ sched-001        │ evt-abc123   │ 2026-04-01 09:00:00  │ 2026-03-24 14:00:00  │ Pending  │
│ sched-002        │ evt-def456   │ 2026-04-01 12:00:00  │ 2026-03-24 14:05:00  │ Pending  │
│ sched-003        │ evt-ghi789   │ 2026-04-02 00:00:00  │ 2026-03-24 14:10:00  │ Pending  │
└──────────────────┴──────────────┴──────────────────────┴──────────────────────┴──────────┘
```

---

## Deliverables

- [ ] `Commands/RateLimit/RateLimitGetCommand.cs`
- [ ] `Commands/RateLimit/RateLimitSetCommand.cs`
- [ ] `Commands/RateLimit/RateLimitRemoveCommand.cs`
- [ ] `Commands/Quota/QuotaGetCommand.cs`
- [ ] `Commands/Quota/QuotaSetCommand.cs`
- [ ] `Commands/Quota/QuotaUsageCommand.cs`
- [ ] `Commands/Schedule/ScheduleListCommand.cs`
- [ ] `Commands/Schedule/ScheduleCancelCommand.cs`
- [ ] `Rendering/RateLimitTableRenderer.cs`
- [ ] `Rendering/QuotaUsageRenderer.cs`
- [ ] `Rendering/ScheduleTableRenderer.cs`
- [ ] Register `ratelimit`, `quota`, and `schedule` branches in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`
