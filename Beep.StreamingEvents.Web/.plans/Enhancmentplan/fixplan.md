# Fix Plan: Broken Pages in Beep.StreamingEvents.Web.Web

## Date: 2026-04-11

## Summary

Investigation of the Blazor Web application revealed **3 broken navigation links** where `NavConstants` defines routes but no corresponding Razor page exists. Clicking these links results in a 404 / not-found behavior.

---

## Issue #1: Metrics Page (CRITICAL)

**Route:** `/metrics`  
**NavConstant:** `NavConstants.Metrics = "/metrics"`  
**NavMenu:** Line 69-72 — "Metrics" link under MONITORING section  
**Status:** NO PAGE EXISTS

### Root Cause
There is no `Metrics.razor` (or any page with `@page "/metrics"`) in `Components/Pages/`. The Metrics link navigates to a route that has no handler.

### Evidence
- `grep` for `@page.*"/metrics"` returned zero results
- No file matching `*Metric*.razor` exists in `Components/Pages/`
- The `MetricCard.razor` in `Components/Shared/` is only a shared component, not a page
- The dashboard (`Overview.razor`) shows metric cards but is not a dedicated metrics page

### Fix Options
1. **Create a new Metrics page** (`Components/Pages/Metrics/MetricsDashboard.razor`) with `@page "/metrics"` that displays comprehensive cluster metrics, historical charts, and KPIs
2. **Redirect to Observability** — Change `NavConstants.Metrics` to point to `/observability` and remove the separate Metrics nav link, since Observability already covers metrics functionality
3. **Merge with Dashboard** — Remove the Metrics nav link and ensure all metrics are visible on the Overview page

### Recommended Fix
**Option 1** — Create a dedicated Metrics page. The Observability page (`/observability`) focuses on real-time monitoring and capabilities. A Metrics page should focus on historical metrics, time-series data, and cluster health trends.

### Implementation Steps
1. Create `Components/Pages/Metrics/MetricsDashboard.razor`
2. Add `@page "/metrics"` directive
3. Use existing `Store.Metrics` Fluxor state (`MetricsState`, `LoadCurrentMetricsAction`, `LoadMetricSeriesAction`)
4. Display time-series charts using existing `TimeSeriesChart`, `ThroughputChart`, `LagAreaChart` shared components
5. Show per-topic metrics, node metrics, and throughput trends
6. Create `Components/Pages/Metrics/MetricsDashboard.razor.cs` code-behind
7. Add `@using` directives for `Store.Metrics`, `Store.Cluster`, and shared chart components

---

## Issue #2: Messages Page (HIGH)

**Route:** `/messages`  
**NavConstant:** `NavConstants.Messages = "/messages"`  
**NavMenu:** Line 32-35 — "Messages" link under CLUSTER section  
**Status:** PAGE EXISTS BUT REQUIRES PARAMETER

### Root Cause
`MessageBrowser.razor` has `@page "/messages/{TopicName}"` — it requires a `TopicName` route parameter. There is no fallback `@page "/messages"` route, so navigating to `/messages` without a topic fails.

### Evidence
- `Components/Pages/Messages/MessageBrowser.razor` line 1: `@page "/messages/{TopicName}"`
- No `@page "/messages"` overload exists
- The page code-behind expects `TopicName` as a required parameter

### Fix Options
1. **Add a parameterless route** — Add `@page "/messages"` to `MessageBrowser.razor` and make `TopicName` optional with a topic selector dropdown
2. **Create a Messages list page** — Create `/messages` as a topic selector page that then navigates to `/messages/{TopicName}`
3. **Redirect to topics** — Change `NavConstants.Messages` to `/topics` since users need to pick a topic first

### Recommended Fix
**Option 1** — Add `@page "/messages"` to `MessageBrowser.razor` as an additional route. When `TopicName` is null/empty, show a topic selector dropdown. When a topic is selected, display the message browser for that topic.

### Implementation Steps
1. Add `@page "/messages"` to `MessageBrowser.razor` (keep existing `@page "/messages/{TopicName}"`)
2. Make `TopicName` parameter optional: `[Parameter] [SupplyParameterFromQuery] public string? TopicName { get; set; }`
3. Add a topic selector dropdown at the top when `TopicName` is null
4. Load topic list from `ClusterState` or API on page init
5. Navigate to `/messages/{selectedTopic}` when user picks a topic

---

## Issue #3: Security Page (MEDIUM)

**Route:** `/security`  
**NavConstant:** `NavConstants.Security = "/security"`  
**NavMenu:** Line 94-97 — "Security & ACL" link under ADMIN section  
**Status:** NO MAIN PAGE EXISTS (sub-pages exist)

### Root Cause
There is no `@page "/security"` page. Security functionality is split across sub-pages:
- `/security/users` — UsersRolesPage.razor
- `/security/api-keys` — ApiKeysPage.razor
- `/security/audit` — AuditLogPage.razor
- `/security/auth` — AuthConfigPage.razor

### Evidence
- `grep` for `@page.*"/security"` (without subpath) returned zero results
- Only sub-routes exist: `/security/audit`, `/security/auth`, `/security/api-keys`, `/security/users`

### Fix Options
1. **Create a Security overview page** — Create `/security` as a landing page with cards/links to all security sub-sections
2. **Redirect to Users/Roles** — Change `NavConstants.Security` to `/security/users` as the default security page
3. **Use tabs** — Create `/security` page with tabs for Users, API Keys, Audit Log, and Auth Config

### Recommended Fix
**Option 1** — Create a Security overview/landing page that provides quick access to all security sub-sections with cards showing status summaries (e.g., user count, active API keys, recent audit events).

### Implementation Steps
1. Create `Components/Pages/Security/SecurityOverviewPage.razor`
2. Add `@page "/security"` directive
3. Display summary cards for Users/Roles, API Keys, Audit Log, and Auth Config
4. Each card links to the respective sub-page
5. Show quick stats (user count, active API keys, recent audit entries)
6. Create code-behind file `SecurityOverviewPage.razor.cs`

---

## Additional Observations

### Pages That Work Correctly
| Route | Page File | Status |
|-------|-----------|--------|
| `/` | `Dashboard/Overview.razor` | OK |
| `/topics` | `Topics/TopicList.razor` | OK |
| `/topics/{TopicName}` | `Topics/TopicDetail.razor` | OK |
| `/consumers` | `Consumers/ConsumerGroupList.razor` | OK |
| `/consumers/{GroupId}` | `Consumers/ConsumerGroupDetail.razor` | OK |
| `/dlq` | `Reliability/DlqBrowser.razor` | OK |
| `/sagas` | `Reliability/SagaTracker.razor` | OK |
| `/outbox` | `Reliability/OutboxMonitor.razor` | OK |
| `/schemas` | `Schema/SchemaList.razor` | OK |
| `/schemas/{Subject}` | `Schema/SchemaDetail.razor` | OK |
| `/tenants` | `Tenant/TenantList.razor` | OK |
| `/tenants/{TenantId}` | `Tenant/TenantDetail.razor` | OK |
| `/observability` | `Observability/ObservabilityDashboard.razor` | OK |
| `/storage` | `Storage/StorageOverviewPage.razor` | OK |
| `/cluster/nodes` | `Cluster/NodeList.razor` | OK |
| `/cluster/local-runtime` | `Cluster/LocalRuntime.razor` | OK |
| `/connectors` | `Connectors/ConnectorList.razor` | OK |
| `/connectors/{Name}` | `Connectors/ConnectorDetail.razor` | OK |
| `/geo-replication` | `GeoReplication/GeoReplicationPage.razor` | OK |
| `/kv-store` | `KvObjectStore/KvObjectStorePage.razor` | OK |
| `/rate-limits` | `RateLimits/RateLimitsPage.razor` | OK |
| `/query` | `BeepQL/QueryConsolePage.razor` | OK |
| `/functions` | `Functions/FunctionList.razor` | OK |
| `/functions/{Name}` | `Functions/FunctionDetail.razor` | OK |
| `/encryption` | `Encryption/EncryptionPage.razor` | OK |

### Pages Without Nav Links (orphaned)
These pages exist but are not linked from the main navigation:
- `/storage/partitions` — `Storage/PartitionStorageViewer.razor`
- `/storage/backup` — `Storage/BackupRestorePage.razor`
- `/security/audit` — `Security/AuditLogPage.razor`
- `/security/auth` — `Security/AuthConfigPage.razor`
- `/security/api-keys` — `Security/ApiKeysPage.razor`
- `/security/users` — `Security/UsersRolesPage.razor`
- `/messages/{TopicName}` — `Messages/MessageBrowser.razor` (only accessible via sub-navigation)

---

## Issue #4: Topic Creation Dialog Does Not Work (HIGH)

**Page:** `/topics` — TopicList.razor  
**Component:** `CreateTopicDialog.razor`  
**Status:** DIALOG RENDERED INLINE INSTEAD OF VIA IDIALOGSERVICE

### Root Cause
`TopicList.razor` renders the `CreateTopicDialog` inline using conditional rendering:
```razor
@if (_showCreateDialog)
{
    <CreateTopicDialog OnClose="CloseCreateDialog" />
}
```

The `<MudDialog>` component requires `IDialogService` to be opened properly through `MudDialogProvider`. When rendered inline, the dialog content has no provider context and will either not display or display broken.

### Evidence
- `TopicList.razor` line 84-87: conditional inline rendering of `<CreateTopicDialog>`
- `CreateTopicDialog.razor` uses `<MudDialog>` which expects `IDialogService` management
- `AdminLayout.razor` line 6 has `<MudDialogProvider>` configured correctly
- `TopicList.razor.cs` does NOT inject or use `IDialogService`
- `CreateTopicDialog.razor.cs` does NOT inject `IDialogService` (uses custom `OnClose` EventCallback instead)

### Fix Options
1. **Use IDialogService** — Inject `IDialogService` into `TopicList`, open dialog with `_dialogService.Show<CreateTopicDialog>()`, handle result via `DialogResult`
2. **Keep inline but change component** — Replace `<MudDialog>` with a `<MudPaper>` modal overlay pattern (not recommended, loses dialog features)

### Recommended Fix
**Option 1** — Use the standard MudBlazor `IDialogService` pattern.

### Implementation Steps
1. In `TopicList.razor.cs`, inject `IDialogService`:
   ```csharp
   [Inject] private IDialogService DialogService { get; set; } = default!;
   ```
2. Replace `OpenCreateDialog()` to use `DialogService.Show<CreateTopicDialog>()`
3. Update `CreateTopicDialog.razor.cs` to inject `IDialogService` and call `DialogService.Close()` instead of `OnClose.InvokeAsync()`
4. Remove `_showCreateDialog` field and the conditional `@if` block in the razor file
5. Handle dialog result to reload the table on success

---

## Priority Order

1. **Metrics Page** (CRITICAL) — Nav link exists, page does not. Users see a broken link.
2. **Topic Creation Dialog** (HIGH) — Create Topic button does not work; dialog cannot display.
3. **Messages Page** (HIGH) — Nav link exists but always fails due to missing required parameter.
4. **Security Page** (MEDIUM) — Nav link exists but no landing page; sub-pages work if accessed directly.

---

## Estimated Effort

| Fix | Complexity | Estimated Time |
|-----|-----------|----------------|
| Metrics Page | Medium | 2-4 hours |
| Topic Creation Dialog | Low | 30 min - 1 hour |
| Messages Page | Low-Medium | 1-2 hours |
| Security Page | Low | 1-2 hours |
| **Total** | | **5-9 hours** |

---

## Testing Recommendations

After implementing fixes:
1. Verify all nav links in `NavMenu.razor` navigate to working pages
2. Test browser refresh on each new page (server-side routing)
3. Verify Fluxor state management works correctly on new pages
4. Check that existing pages are not affected by changes
5. Test responsive layout on all new pages
