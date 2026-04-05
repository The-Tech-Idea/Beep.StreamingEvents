# Phase 20 — Rate Limits & Quotas

> **Goal**: Admin pages for configuring rate-limit rules (per tenant / per topic / global),
> viewing real-time quota usage, and managing scheduled messages.  
> **Reference**: API Management rate-limit UIs / Cloudflare rate-limiting / AWS API Gateway throttling.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 10 (Tenants).

---

## Core DTOs (from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`)

| DTO | Description |
|-----|-------------|
| `RateLimitConfigDto` | Rule name, scope (global/tenant/topic), limit, window, burst |
| `QuotaUsageDto` | Entity name, scope, current usage, limit, % used, reset time |
| `ScheduledMessageDto` | Id, topic, payload preview, fire-at, status (Pending/Fired/Cancelled) |

## Admin Methods (IStreamingAdminService)

**Rate Limits:**
- `ListRateLimitConfigsAsync(ct)` / `GetRateLimitConfigAsync(name, ct)`
- `CreateRateLimitConfigAsync(dto, ct)` / `UpdateRateLimitConfigAsync(dto, ct)` / `DeleteRateLimitConfigAsync(name, ct)`

**Quotas:**
- `ListQuotaUsageAsync(scope, ct)` / `GetQuotaUsageAsync(entity, scope, ct)`
- `ResetQuotaAsync(entity, scope, ct)`

**Scheduled Messages:**
- `ListScheduledMessagesAsync(topic, ct)` / `GetScheduledMessageAsync(id, ct)`
- `CreateScheduledMessageAsync(dto, ct)` / `CancelScheduledMessageAsync(id, ct)`

---

## UI Wireframe

```
Rate Limits & Quotas
══════════════════════════════
[Rate Limits] [Quota Usage] [Scheduled Messages]   ← Tab nav

Rate Limits
────────────────────────────────────────────
Name              Scope     Limit     Window  Burst  Actions
global-publish    Global    10,000    1 min   500    [Edit] [⋮]
tenant-default    Tenant    1,000     1 min   100    [Edit] [⋮]
topic-orders      Topic     5,000     1 min   250    [Edit] [⋮]
                                    [+ Add Rule]

Quota Usage
────────────────────────────────────────────
Name            Scope    Current / Limit    Usage   Reset In
acme-corp       Tenant     8,422 / 10,000   84% ██████████░░  3 min
orders          Topic      4,100 / 5,000    82% █████████░░░  1 min
global          Global    45,000 / 100,000  45% █████░░░░░░░  8 min
                                          [🔄 Refresh]

Scheduled Messages
────────────────────────────────────────────
ID       Topic    Fire At              Status     Actions
sched-1  orders   2025-07-01 09:00     Pending    [Cancel]
sched-2  alerts   2025-07-01 10:30     Pending    [Cancel]
sched-3  reports  2025-06-30 18:00     Fired      —
```

---

## TODO Checklist

### 20-A — Rate Limits Page

**Folder**: `Components/Pages/RateLimits/`

#### `RateLimitsPage.razor`
- [ ] `@page "/rate-limits"`
- [ ] `MudTabs`: Rate Limits, Quota Usage, Scheduled Messages

#### `RateLimitsPage.razor.cs`
- [ ] `IState<RateLimitState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → dispatch `LoadRateLimitConfigsAction`

---

### 20-B — Rate Limit Config List

#### `RateLimitConfigList.razor`
- [ ] `MudTable`: Name, Scope, Limit, Window, Burst, Actions
- [ ] `[+ Add Rule]` → `RateLimitConfigDialog`
- [ ] Edit → same dialog in edit mode
- [ ] Delete → confirm dialog

---

### 20-C — Quota Usage Dashboard

#### `QuotaUsageDashboard.razor`
- [ ] Scope filter: Global / Tenant / Topic
- [ ] `MudTable`: Entity Name, Scope, Current/Limit, Progress bar, Reset In
- [ ] `[Reset]` action per row (admin only) → confirm dialog
- [ ] Auto-refresh toggle (5s SignalR push or poll)

---

### 20-D — Scheduled Messages List

#### `ScheduledMessageList.razor`
- [ ] `MudTable`: ID, Topic, Fire At, Payload preview, Status, Actions
- [ ] `[+ Schedule Message]` → `ScheduledMessageDialog`
- [ ] `[Cancel]` action for pending messages
- [ ] Status chip: Pending (blue), Fired (green), Cancelled (grey)

#### `ScheduledMessageDialog.razor`
- [ ] `MudDialog` — Topic (select), Payload (JSON editor), Fire At (DateTimePicker)
- [ ] Validation: future datetime, valid JSON

---

### 20-E — Dialogs

#### `RateLimitConfigDialog.razor`
- [ ] `MudDialog` — Name, Scope (Global/Tenant/Topic), Limit, Window (duration), Burst
- [ ] Scope dropdown dynamically shows tenant/topic selector
- [ ] Create/Edit mode
- [ ] `[Cancel]` / `[Save]`

---

### 20-F — API Endpoints (ApiService)

#### `RateLimitEndpoints.cs` (partial)

**Rate Limits:**
- [ ] `GET    /api/rate-limits`                     → `admin.ListRateLimitConfigsAsync(ct)`
- [ ] `GET    /api/rate-limits/{name}`               → `admin.GetRateLimitConfigAsync(name, ct)`
- [ ] `POST   /api/rate-limits`                     → `admin.CreateRateLimitConfigAsync(dto, ct)`
- [ ] `PUT    /api/rate-limits/{name}`               → `admin.UpdateRateLimitConfigAsync(dto, ct)`
- [ ] `DELETE /api/rate-limits/{name}`               → `admin.DeleteRateLimitConfigAsync(name, ct)`

**Quotas:**
- [ ] `GET    /api/quotas?scope={scope}`             → `admin.ListQuotaUsageAsync(scope, ct)`
- [ ] `GET    /api/quotas/{entity}?scope={scope}`    → `admin.GetQuotaUsageAsync(entity, scope, ct)`
- [ ] `POST   /api/quotas/{entity}/reset`           → `admin.ResetQuotaAsync(entity, scope, ct)`

**Scheduled Messages:**
- [ ] `GET    /api/scheduled-messages?topic={topic}` → `admin.ListScheduledMessagesAsync(topic, ct)`
- [ ] `GET    /api/scheduled-messages/{id}`           → `admin.GetScheduledMessageAsync(id, ct)`
- [ ] `POST   /api/scheduled-messages`               → `admin.CreateScheduledMessageAsync(dto, ct)`
- [ ] `POST   /api/scheduled-messages/{id}/cancel`   → `admin.CancelScheduledMessageAsync(id, ct)`
- [ ] All endpoints return `OperationResult<T>`

---

### 20-G — Fluxor State (Web.Web)

**Folder**: `Store/RateLimit/`

#### `RateLimitState.cs`
- [ ] `record RateLimitState(ImmutableList<RateLimitConfigDto> Configs, ImmutableList<QuotaUsageDto> Quotas, ImmutableList<ScheduledMessageDto> ScheduledMessages, bool IsLoading, string? Error)`

#### `RateLimitActions.cs`, `RateLimitReducers.cs`, `RateLimitEffects.cs`
#### `IRateLimitApiClient.cs` + `RateLimitApiClient.cs`

---

### 20-H — Form Models (Web.Web)

**Folder**: `Models/RateLimit/`

- [ ] `RateLimitConfigFormModel.cs` — `Name`, `Scope`, `ScopeTarget`, `Limit`, `WindowSeconds`, `BurstLimit`
- [ ] `ScheduledMessageFormModel.cs` — `Topic`, `PayloadJson`, `FireAt`

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/RateLimits/
    RateLimitsPage.razor / .razor.cs
    RateLimitConfigList.razor / RateLimitConfigDialog.razor
    QuotaUsageDashboard.razor
    ScheduledMessageList.razor / ScheduledMessageDialog.razor
  Store/RateLimit/
    RateLimitState.cs / RateLimitFeature.cs / RateLimitActions.cs
    RateLimitReducers.cs / RateLimitEffects.cs
    IRateLimitApiClient.cs / RateLimitApiClient.cs
  Models/RateLimit/
    RateLimitConfigFormModel.cs / ScheduledMessageFormModel.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    RateLimitEndpoints.cs
```

---

*← [Phase 19 — KV & Object Store](Phase-19-KvObjectStore.md) | [Phase 21 — BeepQL Console](Phase-21-BeepQLConsole.md) →*
