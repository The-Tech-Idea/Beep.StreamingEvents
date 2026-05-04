# Phase 1: Fix Broken Pages & Basic Functionality

**Status:** TODO | **Priority:** CRITICAL | **Estimate:** 4-8 hours | **Duration:** 1-2 days

---

## Goal

Fix all currently broken navigation and features identified in `fixplan.md`. After this phase, every link in the navigation menu must lead to a working page.

---

## Context

The application has 4 broken features:

1. **`/metrics` page** — Nav link exists but no Razor page handles the route. Users get a 404.
2. **`/messages` page** — `MessageBrowser.razor` only handles `/messages/{TopicName}`. The nav link to `/messages` fails because no parameterless route exists.
3. **`/security` page** — Nav link points to `/security` but only sub-routes exist (`/security/users`, `/security/api-keys`, etc.).
4. **Topic Creation Dialog** — `CreateTopicDialog` is rendered inline with `@if (_showCreateDialog)` instead of using `IDialogService`. The `<MudDialog>` component requires the dialog service provider to render correctly.

---

## 1.1 Create `/metrics` Page

### Files to Create
- `Beep.StreamingEvents.Web.Web/Components/Pages/Metrics/MetricsDashboard.razor`
- `Beep.StreamingEvents.Web.Web/Components/Pages/Metrics/MetricsDashboard.razor.cs`

### Requirements
- `@page "/metrics"` directive
- `@layout AdminLayout`
- Use Fluxor state: `IState<MetricsState>` and `IState<ClusterState>`
- Dispatch `LoadCurrentMetricsAction` and `LoadMetricSeriesAction` on init
- Display time-series charts using existing shared components:
  - `TimeSeriesChart` for message rate trends
  - `ThroughputChart` for bytes in/out
  - `LagAreaChart` for consumer lag over time
- Show per-topic metrics table
- Show node metrics summary
- Add auto-refresh timer (use `System.Timers.Timer`, similar to `Overview.razor.cs`)
- Include loading states and error handling

### Existing Components to Reuse
- `Components/Shared/Charts/TimeSeriesChart.razor`
- `Components/Shared/ThroughputChart.razor`
- `Components/Shared/LagAreaChart.razor`
- `Components/Shared/MetricCard.razor`

### Existing Store to Use
- `Store/Metrics/MetricsState.cs` — `MetricsState`, `LoadCurrentMetricsAction`, `LoadMetricSeriesAction`
- `Store/Metrics/MetricsEffects.cs` — calls `AdminClient.GetCurrentMetricsAsync()` and `AdminClient.GetMetricSeriesAsync()`
- `Store/Metrics/MetricsReducers.cs`

### Reference Implementation
Use `Overview.razor.cs` as a template for the timer pattern and Fluxor integration.

---

## 1.2 Fix `/messages` Page

### Files to Modify
- `Beep.StreamingEvents.Web.Web/Components/Pages/Messages/MessageBrowser.razor`
- `Beep.StreamingEvents.Web.Web/Components/Pages/Messages/MessageBrowser.razor.cs`

### Changes
1. Add `@page "/messages"` alongside existing `@page "/messages/{TopicName}"`
2. Make `TopicName` optional:
   ```csharp
   [Parameter]
   [SupplyParameterFromQuery]
   public string? TopicName { get; set; }
   ```
3. When `TopicName` is null, show a topic selector dropdown:
   - Load topic list from `AdminClient.GetTopicsAsync()` on init
   - Display dropdown with all available topics
   - On selection, navigate to `/messages/{selectedTopic}`
4. When `TopicName` is set, show the existing message browser UI

### UI Layout for Topic Selection
```
┌─────────────────────────────────────────┐
│  Messages                                │
│                                          │
│  Select a topic to browse messages:      │
│  ┌─────────────────────────────┐         │
│  │ [Select topic ▼]            │         │
│  └─────────────────────────────┘         │
│                                          │
│  Recent topics:                          │
│  - orders-events     (1.2M messages)     │
│  - user-activity     (890K messages)     │
│  - system-logs       (3.4M messages)     │
└─────────────────────────────────────────┘
```

---

## 1.3 Create `/security` Landing Page

### Files to Create
- `Beep.StreamingEvents.Web.Web/Components/Pages/Security/SecurityOverviewPage.razor`
- `Beep.StreamingEvents.Web.Web/Components/Pages/Security/SecurityOverviewPage.razor.cs`

### Requirements
- `@page "/security"` directive
- `@layout AdminLayout`
- Display 4 summary cards in a grid:

| Card | Link | Stats to Show |
|------|------|---------------|
| Users & Roles | `/security/users` | Total users, roles assigned |
| API Keys | `/security/api-keys` | Active keys, recently created |
| Audit Log | `/security/audit` | Recent entries, total count |
| Auth Configuration | `/security/auth` | Auth provider status |

### UI Layout
```
┌─────────────────────────────────────────────────┐
│  Security & ACL                                  │
│  Manage access control, authentication, and audit│
├────────────┬────────────┬────────────┬──────────┤
│ Users      │ API Keys   │ Audit Log  │ Auth     │
│ & Roles    │            │            │ Config   │
│            │            │            │          │
│ 5 users    │ 12 active  │ 1,234      │ LDAP     │
│ 3 roles    │ 2 new      │ entries    │ Connected│
│            │ today      │            │          │
│ [Manage →] │ [Manage →] │ [View →]   │ [Config →]│
└────────────┴────────────┴────────────┴──────────┘
```

### API Calls Needed
- `AdminClient.GetUsersAsync()` — for user count
- `AdminClient.GetApiKeysAsync()` — for API key count
- `AdminClient.GetAuditLogTotalCountAsync()` — for audit entry count
- `AdminClient.GetAuthConfigAsync()` — for auth provider status

---

## 1.4 Fix Topic Creation Dialog

### Files to Modify
- `Beep.StreamingEvents.Web.Web/Components/Pages/Topics/TopicList.razor`
- `Beep.StreamingEvents.Web.Web/Components/Pages/Topics/TopicList.razor.cs`
- `Beep.StreamingEvents.Web.Web/Components/Pages/Topics/CreateTopicDialog.razor.cs`

### Current Problem
```razor
<!-- TopicList.razor line 84-87 -->
@if (_showCreateDialog)
{
    <CreateTopicDialog OnClose="CloseCreateDialog" />
}
```
This renders `<MudDialog>` inline without `IDialogService` context. The dialog has no provider and won't display correctly.

### Fix Steps

#### TopicList.razor.cs
1. Add injection:
   ```csharp
   [Inject] private IDialogService DialogService { get; set; } = default!;
   ```
2. Remove `_showCreateDialog` field
3. Replace `OpenCreateDialog()`:
   ```csharp
   private async Task OpenCreateDialog()
   {
       var options = new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true };
       var result = await DialogService.Show<CreateTopicDialog>("Create Topic", options).Result;
       if (result is not null && !result.Canceled && _table is not null)
           await _table.ReloadServerData();
   }
   ```
4. Remove `CloseCreateDialog()` method

#### TopicList.razor
1. Remove the `@if (_showCreateDialog)` block entirely (lines 84-87)

#### CreateTopicDialog.razor.cs
1. Add injection:
   ```csharp
   [CascadingParameter] private MudDialogInstance MudDialog { get; set; } = default!;
   ```
2. Remove `OnClose` EventCallback parameter
3. Replace `OnClose.InvokeAsync()` with `MudDialog.Close(DialogResult.Ok(true))` in `Submit()` and `MudDialog.Cancel()` in `Cancel()`

---

## Deliverables

- [ ] `/metrics` page exists and displays metrics data
- [ ] `/messages` page works with topic selector when no topic specified
- [ ] `/security` page shows overview cards linking to sub-pages
- [ ] Create Topic button opens a proper MudBlazor dialog
- [ ] All nav links in `NavMenu.razor` navigate to working pages
- [ ] Build succeeds without errors
- [ ] Manual test of all fixed pages passes

---

## Dependencies

- None — this phase can start immediately
- Requires existing Fluxor stores and shared chart components (already in codebase)
- Requires `MudDialogProvider` in `AdminLayout.razor` (already present at line 6)

---

## Testing Plan

1. Navigate to `/metrics` — should render metrics dashboard
2. Navigate to `/messages` — should show topic selector
3. Select a topic from selector — should navigate to `/messages/{topic}`
4. Navigate to `/security` — should show 4 summary cards
5. Click each security card — should navigate to respective sub-page
6. Go to `/topics`, click "Create Topic" — should open modal dialog
7. Fill in topic details and submit — should create topic and close dialog
8. Refresh browser on each new page — should work (server-side routing)
