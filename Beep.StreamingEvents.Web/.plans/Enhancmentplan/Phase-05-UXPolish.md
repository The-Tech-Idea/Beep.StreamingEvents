# Phase 5: UX Polish & User Friendliness

**Status:** IN_PROGRESS | **Priority:** MEDIUM | **Estimate:** 32-48 hours | **Duration:** 4-6 days

---

## Goal

Make all pages intuitive, responsive, and production-ready. Improve navigation structure, add consistent UX patterns, and provide onboarding help.

---

## 5.1 Navigation Restructuring

### Current Navigation
```
CLUSTER: Overview, Nodes, Local Runtime, Topics, Consumer Groups, Messages, Schema Registry
RELIABILITY: Dead Letter Queue, Sagas, Outbox
MONITORING: Metrics, Observability
ADMIN: Tenants, Storage, Security & ACL
PLATFORM: Connectors, Geo-Replication, KV/Object Store, Rate Limits, BeepQL Console, Functions, Encryption Keys
```

### Proposed Navigation
```
DASHBOARD
  Overview          — Cluster health, throughput, key metrics
  Topology          — Visual node/partition map (from Phase 4)

STREAMS
  Topics            — List, create, detail with partitions/messages
  Messages          — Browse by topic, produce, live tail
  Consumer Groups   — List, detail, reset offsets
  Schema Registry   — List, register, compatibility

RELIABILITY
  Dead Letter Queue — Browse, replay, purge
  Sagas             — Track, compensate
  Outbox            — Monitor, retry

MONITORING
  Metrics           — Historical charts, trends
  Observability     — Real-time, capabilities, alerts
  Alert Rules       — Create, manage, mute

PLATFORM
  Connectors        — Source/sink, configure
  Functions         — Deploy, manage
  BeepQL Console    — Query, continuous queries
  Geo-Replication   — Clusters, policies
  KV / Object Store — Buckets, objects

ADMIN
  Tenants           — Create, manage, quotas
  Rate Limits       — Configure per tenant/client
  Storage           — Providers, migration, backup/restore
  Security & ACL    — Users, roles, API keys, audit
  Encryption        — Generate, rotate keys
  Cluster Config    — Settings, node management
```

### Implementation
1. Update `NavConstants.cs` with new route constants
2. Update `NavMenu.razor` with new structure
3. Add redirects for old routes (preserve bookmarks)
4. Test all navigation links

### Status Update
- Implemented the Phase 5 canonical route model in `NavConstants.cs` with grouped `/dashboard`, `/streams`, `/reliability`, `/monitoring`, `/platform`, and `/admin` paths.
- Updated `NavMenu.razor` to match the proposed information architecture, including moving rate limits and encryption into `ADMIN` and surfacing `Topology` plus `Alert Rules` in the primary menu.
- Added `LegacyRouteMap` and `LegacyRouteRedirect.razor` so old flat routes and cluster routes now redirect to the new canonical URLs instead of breaking saved bookmarks.
- Moved page components and in-app links to the new canonical routes, including cluster detail/config pages under `/admin/cluster/*` and stream pages under `/streams/*`.
- Validation: `dotnet build .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Web.Web\Beep.StreamingEvents.Web.Web.csproj -nologo -clp:ErrorsOnly` succeeded, and `dotnet test .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Web.Tests\Beep.StreamingEvents.Web.Tests.csproj -nologo -clp:ErrorsOnly --filter LegacyRouteMapTest` passed 27 tests with 0 failures.

---

## 5.2 Page-Specific Improvements

### Topics Page
- [x] Add visual partition distribution chart (bar chart showing message count per partition)
- [x] Show success toast after topic creation with link to detail page
- [x] Add bulk delete with confirmation dialog
- [x] Add topic config editor in detail view (inline editing)

### Status Update
- Added a reusable `PartitionDistributionChart` plus topic-detail summary chips so partition message distribution is visible without scanning the raw partition table.
- Updated `TopicList` to support current-page selection, bulk delete confirmation, and snackbar-based topic creation feedback with an action that deep-links into the newly created topic.
- Kept the existing inline topic config editor in `TopicDetail` and added explicit snackbar feedback for successful saves and failed updates.
- Validation: filtered web build summary reported `Build succeeded.` and `dotnet test .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Web.Tests\Beep.StreamingEvents.Web.Tests.csproj -nologo --filter TopicPageHelpersTest` passed 4 tests with 0 failures.
- Residual test-suite issue: the full web test project still has two unrelated `PersistenceBackendParityRegressionTest` failures caused by `admin.db` file locking during execution.

### Messages Page
- [x] Add message viewer with JSON syntax highlighting
- [x] Add message filtering by key, headers, time range
- [x] Add live tail mode with auto-scroll toggle
- [x] Add message producer with template support (JSON, text, binary)

### Status Update
- Added `MessageValueFormatter` and updated `MessageValueViewer` so JSON payloads now render with syntax-highlighted markup while binary/base64 payloads still fall back to raw display.
- Expanded the end-to-end messages contract to support paged results plus key, value, header, and from/to timestamp filtering across the Blazor page, Fluxor store, typed client, API endpoint, and admin message service.
- Upgraded `MessageBrowser` with date-range filters, live-tail polling with append semantics, and an auto-scroll toggle backed by a small `js/messages.js` helper.
- Reworked `MessageProducerPanel` around explicit JSON/text/binary templates and encoding-aware payload submission so the backend can validate JSON, decode base64 payloads, and apply the correct content headers.
- Validation: `dotnet test .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Web.Tests\Beep.StreamingEvents.Web.Tests.csproj -nologo -clp:ErrorsOnly --filter "StreamingAdminHttpClientMessageRoutesTest|MessageValueFormatterTest"` passed 2 tests, and `dotnet test .\Beep.StreamingEvents.Tests\Beep.StreamingEvents.Tests.csproj -nologo -clp:ErrorsOnly --filter "AdminMessageReliabilityRegressionTest"` passed 2 tests.
- Residual test-suite issue: the full web test project can still hit unrelated `PersistenceBackendParityRegressionTest` failures caused by `admin.db` file locking during execution.

### Consumer Groups Page
- [x] Add lag visualization per partition (mini bar chart in table row)
- [x] Add group state timeline (when group changed state: Empty → Stable → Rebalancing)
- [x] Add offset reset with preview (show impact before committing)

### Status Update
- `ConsumerGroupDetail` already renders per-partition lag bars in the offsets table and a lag summary chart in the group summary card, while the list page also shows lag bars for group-level scanability.
- The consumer detail page exposes a session-observed state timeline that records transitions such as rebalancing and stable states with member-count and lag context.
- `ResetOffsetDialog` already includes an inline preview that shows per-partition requested/effective targets plus replay/skip totals before the reset is submitted.
- Validation: `dotnet build .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Web.Web\Beep.StreamingEvents.Web.Web.csproj -nologo -clp:ErrorsOnly` succeeded, and `dotnet test .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Web.Tests\Beep.StreamingEvents.Web.Tests.csproj -nologo --filter "ConsumerGroupPageHelpersTest"` passed 2 tests with 0 failures.

### Dashboard/Overview
- [x] Add customizable dashboard widgets (drag to reorder)
- [x] Add time range selector (5m, 1h, 24h, 7d)
- [x] Add export dashboard as image/PDF
- [x] Add alert threshold configuration inline

### Status Update
- Updated `Overview` so the throughput panel can switch between 5m, 1h, 24h, and 7d history windows while the snapshot cards continue using live Fluxor state.
- Added dashboard widget customization with drag/drop and arrow-button reordering, per-widget visibility toggles, and browser local-storage persistence for the chosen layout.
- Added dashboard export actions that generate an SVG snapshot for image downloads and open a print-ready PDF flow from the same captured overview surface.
- Added an inline dashboard alert-threshold panel that loads existing rules, quick-creates the core dashboard thresholds, and supports mute/unmute without leaving the overview page.
- Expanded `OverviewPageHelpersTest` to cover widget visibility changes, directional shifting, and chronological metric-history mapping alongside the existing normalization and range-query assertions.
- Validation: `dotnet build .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Web.Web\Beep.StreamingEvents.Web.Web.csproj -nologo` succeeded with the repo's existing warnings, and `dotnet test .\Beep.StreamingEvents.Web\Beep.StreamingEvents.Web.Tests\Beep.StreamingEvents.Web.Tests.csproj -nologo --filter "OverviewPageHelpersTest"` passed 6 tests with 0 failures.

---

## 5.3 General UX Improvements

### Loading States
Replace all empty/blank states with MudBlazor skeleton loaders:
```razor
@if (_isLoading)
{
    <MudSkeleton Height="200px" />
}
else
{
    // actual content
}
```

### Error Handling
Add consistent error banners with retry:
```razor
@if (_error is not null)
{
    <MudAlert Severity="Severity.Error" Class="mb-4">
        @_error
        <MudButton Size="Size.Small" OnClick="Retry">Retry</MudButton>
    </MudAlert>
}
```

### Confirmation Dialogs
All destructive operations must show confirmation:
```csharp
var result = await DialogService.ShowMessageBox(
    "Delete Topic",
    $"Are you sure you want to delete '{topic.Name}'? This cannot be undone.",
    yesText: "Delete", cancelText: "Cancel");
if (result == true) { /* proceed */ }
```

### Success Notifications
Use MudBlazor Snackbar for all successful operations:
```csharp
Snackbar.Add("Topic created successfully", Severity.Success);
```

### Search & Filter
- Add search bar to all list pages
- Add filter chips for common filters
- Save filter preferences in local storage

### Pagination
- Consistent across all tables
- Page size options: 10, 25, 50, 100
- Remember last page size per page

### Responsive Design
- Test on 768px (tablet) and 375px (mobile)
- Collapsible sidebar on small screens
- Stack grid items on narrow screens

### Dark Mode
- Verify all new pages work with MudBlazor dark theme
- Test chart colors in dark mode

### Keyboard Shortcuts
| Shortcut | Action |
|----------|--------|
| `Ctrl+K` | Focus search |
| `Ctrl+R` | Refresh current page |
| `Ctrl+N` | Create new (context-dependent) |
| `?` | Show keyboard shortcuts help |

### Export
- Add CSV export for all tables
- Add JSON export for metrics data
- Use `Microsoft.JSInterop` for client-side file download

---

## 5.4 Onboarding & Help

### Setup Wizard Improvements
- Improve existing `WizardStep1-4.razor` pages
- Add progress indicator
- Add skip option for experienced users
- Add "test connection" button at each step

### Tooltips
- Add `MudTooltip` to complex configuration fields
- Include example values in placeholder text
- Add "Learn more" links to documentation

### Empty States
Replace "No records found" with helpful content:
```razor
<NoRecordsContent>
    <MudText Typo="Typo.h6">No topics yet</MudText>
    <MudText Color="Color.Secondary">Create your first topic to start streaming events.</MudText>
    <MudButton StartIcon="@Icons.Material.Filled.Add" OnClick="OpenCreateDialog">
        Create Topic
    </MudButton>
</NoRecordsContent>
```

### Documentation Links
- Add docs link to each navigation section header
- Link to relevant docs from page headers
- Use `https://kilo.ai/docs` or project-specific docs URL

### Demo Mode
- Add "Load Demo Data" button on empty dashboard
- Populates sample topics, messages, consumer groups
- Clearly marked as demo data with warning banner

---

## Deliverables

- [ ] Navigation restructured and all links tested
- [ ] Old routes redirect to new routes
- [ ] All page-specific improvements implemented
- [ ] Skeleton loaders on all pages
- [ ] Consistent error banners with retry
- [ ] Confirmation dialogs for destructive operations
- [ ] Success toast notifications
- [ ] Search & filter on all list pages
- [ ] Consistent pagination
- [ ] Responsive design verified on tablets
- [ ] Dark mode works on all pages
- [ ] Keyboard shortcuts implemented
- [ ] CSV/JSON export for tables
- [ ] Setup wizard improved
- [ ] Tooltips on complex fields
- [ ] Helpful empty states
- [ ] Documentation links added
- [ ] Demo mode available

---

## Dependencies

- Phase 4 (Node Management) — topology view is part of new navigation
- Phase 3 (Real-Time Data) — dashboard improvements depend on live data

---

## Testing Plan

1. Navigate through all sections — verify structure matches proposed layout
2. Test responsive design at 768px and 375px
3. Toggle dark mode on every page — verify readability
4. Use keyboard shortcuts — verify all work
5. Export a table to CSV — verify file downloads correctly
6. Trigger an error — verify error banner with retry appears
7. Delete a topic — verify confirmation dialog appears
8. Create a topic — verify success toast appears
9. Visit empty page — verify helpful empty state content
10. Click "Load Demo Data" — verify demo data populates with warning banner
