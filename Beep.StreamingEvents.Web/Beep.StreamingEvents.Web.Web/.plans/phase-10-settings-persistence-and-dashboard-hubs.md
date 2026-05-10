# Phase 10 — UX: Settings Persistence + Dashboard Hub Simplification

> **Goal:** Persist user-facing beginner settings reliably and keep the main dashboard focused on cluster orientation instead of mixing monitoring, alert editing, and platform detail into one landing page.

---

## Problem Statement

### Saved settings do not survive returning to the page

| Problem | Impact |
|---------|--------|
| Beginner settings page shows hardcoded mode text instead of loading the saved workspace mode | Users cannot trust what the settings page says after navigation or reload |
| Demo mode exists only in service memory | Demo state disappears after a fresh page load, so beginner pages and the banner stop reflecting the last chosen setting |
| Beginner shell components do not reload saved demo state on first render | Page-level UI can drift from stored user intent |

### Main dashboard is too dense for a landing page

| Problem | Impact |
|---------|--------|
| Dashboard mixes alert authoring, metric widgets, topology cards, and workspace navigation | The page competes with Monitoring, Cluster, and Platform instead of acting like a parent overview |
| Landing page emphasizes implementation surfaces instead of a cluster snapshot | Users do not get the quick answer to "is the system okay and where should I go next?" |
| Node and cluster summary information is not presented as a clear drill-down table | Users cannot move from overview to detail in one obvious step |

---

## Affected Files

| File | Change Type |
|------|-------------|
| `Services/UX/DemoModeService.cs` | Add browser persistence for demo mode state |
| `Components/Pages/Beginner/Settings/BeginnerSettings.razor` | Bind mode cards and status copy to real saved state |
| `Components/Pages/Beginner/Settings/BeginnerSettings.razor.cs` | Load persisted mode/demo state on first render |
| `Components/Shared/Mode/DemoModeBanner.razor` | Reload persisted demo state for beginner shell consistency |
| `Components/Pages/Dashboard/Overview.razor` | Replace dense operational dashboard with cluster snapshot + node inventory + workspace links |
| `Components/Pages/Dashboard/Overview.razor.cs` | Remove widget-board orchestration and drive the simplified dashboard model |
| `Components/Pages/Dashboard/OverviewPageHelpers.cs` | Remove widget-only models/helpers, keep shared history/query formatting helpers |
| `Services/Dashboard/DashboardPreferenceService.cs` | Delete obsolete widget-preference runtime service |
| `Program.cs` | Remove obsolete dashboard-preference DI registration |
| `Components/Pages/Security/SecurityOverviewPage.razor` | Collapse duplicate summary layers into a single security snapshot + next-step hub |
| `Components/Pages/Security/SecurityOverviewPage.razor.cs` | Expose snapshot rows for the simplified security landing page |
| `Components/Pages/Storage/StorageOverviewPage.razor` | Replace filter/export workbench with storage snapshot + provider inventory |
| `Components/Pages/Storage/StorageOverviewPage.razor.cs` | Remove workbench-only state and expose snapshot/inventory data for the landing page |
| `Components/Pages/Metrics/MetricsDashboard.razor` | Make the operator page summary-first and collapse heavier metric sections behind expansion panels |
| `Components/Pages/Observability/ObservabilityDashboard.razor` | Make the operator page summary-first and move deeper observability views behind expansion panels |
| `Components/Pages/Cluster/NodeDetail.razor` | Make the node detail route summary-first and collapse deep cluster operator sections behind expansion panels |

---

## Task List

### 10.1 — Persist demo mode in browser storage

- Store demo-mode state in `localStorage`
- Restore saved state on first render without requiring the settings page to be visited first
- Keep the service contract circuit-safe for Blazor Server

### 10.2 — Make the beginner settings page state-driven

- Load saved UI mode on first render
- Load saved demo mode on first render
- Replace hardcoded “Simple View Active” copy with the actual current state
- Keep the mode choices as explicit cards with clear actions

### 10.3 — Keep the beginner demo banner aligned with saved state

- Load persisted demo state when the banner first renders
- Ensure the banner reflects the same setting after leaving and returning to beginner pages

### 10.4 — Redesign the main dashboard as a real overview hub

- Replace the widget-heavy landing page with a cluster snapshot table
- Add a node inventory table with detail buttons
- Keep only orientation-level alerts on the landing page
- Route detailed work to Cluster, Monitoring, Streams, Platform, and Admin child pages

### 10.5 — Review adjacent overview routes after the dashboard trim

- Inspect the remaining top-level hubs to confirm they still behave like routing pages rather than operational workbenches
- Identify any child landing pages that still violate the snapshot-first navigation pattern

### 10.6 — Trim the dense child overview pages

- Simplify `SecurityOverviewPage` into one security snapshot table plus clear next-step routing
- Simplify `StorageOverviewPage` into a storage snapshot, action-oriented next steps, and a basic provider inventory
- Keep detailed operator workflows in the owning child pages or dialogs instead of stacking them into the landing page

### 10.7 — Focused validation

- Build `Beep.StreamingEvents.Web.Web.csproj`
- Confirm no new errors in the web project

### 10.8 — Remove dead dashboard widget-preference runtime

- Delete the widget-preference service and DI registration that the simplified dashboard no longer calls
- Remove widget-only helper constants/models from `OverviewPageHelpers`
- Keep the history query and display-format helpers still used by `Overview` and `MetricsHistoryService`

### 10.9 — Trim busy second-tier monitoring pages

- Keep `Metrics` and `Observability` as operator pages, but stop rendering every detail surface at once
- Add a clear top summary and “work from here” layer before the charts and raw tables
- Move raw tables, node cards, and deeper tabbed views into expansion panels so the initial page load reads as a focused workflow instead of an instrumentation wall

### 10.10 — Trim busy cluster detail routes

- Keep `NodeDetail` as a full operator page, but stop showing configuration editing, storage health, runtime counters, audit filters, and hosted partitions as one long default surface
- Add a node snapshot and “work from here” layer above the editable sections
- Move the deep operator areas into expansion panels so the first view stays scannable while preserving full functionality

### 10.11 — Follow-up browser review

- Verify mode/demo persistence in the running app after navigation and reload
- Verify the dashboard drill-down flow feels clear in browser, not only in code/build
- Verify the security/storage overview routes now feel like simple hubs instead of workbenches
- Verify the monitoring operator pages still surface the needed detail after the new collapsed-section layout
- Verify the node detail page still supports the expected config, activity, and hosted-partition workflows after the new collapsed layout

---

## Acceptance Criteria

- Beginner settings page reflects the actual saved mode and demo state after returning to the page
- Demo banner remains consistent with saved demo mode after reload
- Main dashboard starts with cluster posture and node inventory, not function-level operational detail
- The landing page offers obvious drill-down paths into the owning child dashboards
- Security and storage landing pages stay focused on posture + next action rather than embedding the full working surface
- The codebase no longer carries unused widget-preference runtime services from the pre-simplification dashboard
- Metrics and Observability start with a clear operator snapshot and no longer present every deep table/tab by default
- Node Detail starts with a node snapshot and no longer renders all deep cluster sections at once
- Web project build succeeds