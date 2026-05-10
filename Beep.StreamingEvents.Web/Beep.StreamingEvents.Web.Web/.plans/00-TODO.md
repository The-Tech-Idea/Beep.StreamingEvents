# Web Refactor — Master TODO Tracker

> Last updated: 2026-05-05
>
> **Three goals driving this refactor:**
> 1. Razor page code-behinds contain only UI triggers and service/dispatcher calls — all domain logic lives in dedicated C# service classes.
> 2. Every service interface exposes a consistent lifecycle contract: `Start / Suspend / Stop`.
> 3. No class (Timer, CTS, SemaphoreSlim, etc.) is instantiated more than once across multiple pages — ownership lives in the service, not the page.

---

## Status key
| Symbol | Meaning |
|--------|---------|
| ☐ | Not started |
| 🔄 | In progress |
| ✅ | Done |
| ❌ | Blocked |

---

## Phase 1 — Extract Shared Page Domain Services
> Full spec: [phase-1-domain-services.md](phase-1-domain-services.md)

| # | Task | Status |
|---|------|--------|
| 1.1 | Create `IPollingPageService` + `PollingPageService` | ✅ |
| 1.2 | Create `IListPageService<TItem>` base contract | ✅ |
| 1.3 | Create `ExportPageService` (one export helper for all list pages) | ✅ |
| 1.4 | Move timer + `PeriodicUpdateAsync` out of `Overview` → `PollingPageService` | ✅ |
| 1.5 | Move timer + `PeriodicUpdateAsync` out of `MetricsDashboard` → `PollingPageService` | ✅ |
| 1.6 | Move `TopicMetricRow` aggregation out of `MetricsDashboard` → `MetricsDomainService` | ✅ |
| 1.7 | Move alert-rule loading + threshold sync out of `Overview` → `AlertRulesDomainService` | ✅ |
| 1.8 | Move history series loading out of `Overview` → `MetricsHistoryService` | ✅ |
| 1.9 | Move ClusterTopology graph/partition logic → `ClusterTopologyDomainService` | ✅ |
| 1.10 | Move MessageBrowser tailing loop → `MessageTailingService` | ✅ |
| 1.11 | Move widget preference localStorage R/W → `DashboardPreferenceService` | ✅ |
| 1.12 | Register all new services as `AddScoped` in `Program.cs` | ✅ |
| 1.13 | Build verification — zero errors | ✅ |

---

## Phase 2 — Service Lifecycle Interface (Start / Suspend / Stop)
> Full spec: [phase-2-service-lifecycle.md](phase-2-service-lifecycle.md)

| # | Task | Status |
|---|------|--------|
| 2.1 | Define `IControllableService` in `Services/` | ✅ |
| 2.2 | Define `ServiceState` enum (`Stopped / Starting / Running / Suspended / Stopping / Error`) | ✅ |
| 2.3 | Implement on `IStreamingHubService` / `StreamingHubService` | ✅ |
| 2.4 | Implement on `PollingPageService` | ✅ |
| 2.5 | Implement on `MessageTailingService` | ✅ |
| 2.6 | Implement on `IDemoModeService` / `DemoModeService` | ✅ |
| 2.7 | Update `ConnectivityEffects` to call `StartAsync / SuspendAsync / StopAsync` | ✅ |
| 2.8 | Update `ServicesPage.razor` + code-behind to reflect `ServiceState` | ✅ |
| 2.9 | Map `ServiceState` → `ConnectivityState` reducer | ✅ |
| 2.10 | Build + smoke-test Admin → Services page | ✅ |

---

## Phase 3 — Singleton Enforcement (One-Instance Rule)
> Full spec: [phase-3-singleton-enforcement.md](phase-3-singleton-enforcement.md)

| # | Task | Status |
|---|------|--------|
| 3.1 | `System.Timers.Timer` ownership moves into `PollingPageService` only | ✅ |
| 3.2 | `CancellationTokenSource` ownership moves into each domain service | ✅ |
| 3.3 | `SemaphoreSlim` ownership moves into `MetricsHistoryService` | ✅ |
| 3.4 | `TableExportColumn<T>` arrays moved to static column registry per domain | ✅ |
| 3.5 | `List<BreadcrumbItem>` construction moved to `BreadcrumbFactory` static helper | ✅ |
| 3.6 | Confirm `IStreamingAdminClient` — scoped-singleton (one per Blazor circuit) | ✅ |
| 3.7 | Confirm `IStreamingHubService` — scoped-singleton (one per Blazor circuit) | ✅ |
| 3.8 | Audit: no `new SomeService()` in any page code-behind | ✅ |
| 3.9 | Build verification | ✅ |

---

## Phase 4 — Thin Razor Pages (Wire-Up Pass)
> Full spec: [phase-4-razor-thindown.md](phase-4-razor-thindown.md)

| # | Task | Status |
|---|------|--------|
| 4.1 | Thin `Overview.razor.cs` — move static display helpers to `OverviewPageHelpers` | ✅ |
| 4.2 | Thin `MetricsDashboard.razor.cs` — merged into `ObservabilityDashboard` (no separate file) | ✅ |
| 4.3 | Thin `ClusterTopology.razor.cs` — already 36 lines, fully compliant | ✅ |
| 4.4 | Thin `MessageBrowser.razor.cs` — already uses `TailingService` + `BreadcrumbFactory`, compliant | ✅ |
| 4.5 | Thin `ConnectorList.razor.cs` — replaced inline export boilerplate with `IExportPageService` | ✅ |
| 4.6 | Thin `TopicList.razor.cs` — replaced inline export boilerplate with `IExportPageService` | ✅ |
| 4.7 | Thin `TenantList.razor.cs` — replaced inline export boilerplate with `IExportPageService` | ✅ |
| 4.8 | Thin `ObservabilityDashboard.razor.cs` — replaced inline `Threading.Timer` with `IPollingPageService` | ✅ |
| 4.9 | Rule check: no code-behind method has >10 lines of domain logic | ✅ |
| 4.10 | Final build + full page smoke-test | ✅ |

---

---

## Phase 5 — UX: Beginner-by-Default + Mode Switch
> Full spec: [phase-5-ux-beginner-default.md](phase-5-ux-beginner-default.md)

| # | Task | Status |
|---|------|--------|
| 5.1 | `UIModeService` — change fallback default from `Advanced` → `Beginner` | ✅ |
| 5.2 | Create `ModeSwitchToggle.razor` + `.razor.cs` shared AppBar component | ✅ |
| 5.3 | Wire `<ModeSwitchToggle>` into `AdminLayout.razor` AppBar | ✅ |
| 5.4 | Replace bare text label in `BeginnerLayout.razor` AppBar with `<ModeSwitchToggle>` | ✅ |
| 5.5 | Build verification — 0 errors | ✅ |

---

## Phase 6 — UX: Advanced Nav Reorganization
> Full spec: [phase-6-ux-nav-reorganization.md](phase-6-ux-nav-reorganization.md)

| # | Task | Status |
|---|------|--------|
| 6.1 | DASHBOARD section — keep flat (Overview + Topology always visible) | ✅ |
| 6.2 | STREAMS `MudNavGroup` — Topics, Messages, Consumer Groups, Schema Registry (expanded) | ✅ |
| 6.3 | RELIABILITY `MudNavGroup` — DLQ, Sagas, Outbox (collapsed) | ✅ |
| 6.4 | MONITORING `MudNavGroup` — Metrics, Observability, Alert Rules (expanded) | ✅ |
| 6.5 | PLATFORM `MudNavGroup` — Connectors, Functions, BeepQL, Geo-Replication, KV Store (collapsed) | ✅ |
| 6.6 | CLUSTER `MudNavGroup` — Cluster Config, Nodes, Local Runtime, Services (collapsed) | ✅ |
| 6.7 | ADMIN `MudNavGroup` — Tenants, Rate Limits, Storage, Security, Encryption (collapsed) | ✅ |
| 6.8 | TOOLS `MudNavGroup` — Migration, Diagnostics, Import/Export (collapsed) | ✅ |
| 6.9 | Add `.beep-nav-group` indent CSS in `app.css` | ✅ |
| 6.10 | Build + visual review | ✅ |

---

## Phase 7 — UX: Beginner Nav Redesign + Layout Polish
> Full spec: [phase-7-ux-layout-polish.md](phase-7-ux-layout-polish.md)

| # | Task | Status |
|---|------|--------|
| 7.1 | Redesign `BeginnerNavMenu.razor` — 3 sections (GET STARTED, MY TOPICS, MY CONSUMERS), ≤7 links | ✅ |
| 7.2 | Add "Ready to explore more?" footer CTA in Beginner drawer | ✅ |
| 7.3 | `AdminLayout.razor` — remove `Dense="true"` from `MudAppBar` | ✅ |
| 7.4 | `AdminLayout.razor` — bump AppBar cluster name, chip, and version font sizes | ✅ |
| 7.5 | `BeginnerLayout.razor` — standardize brand `Typo` and replace inline drawer font styles with CSS classes | ✅ |
| 7.6 | `MainLayout.razor` — retire dead bare-HTML layout (replace with Dashboard redirect) | ✅ |
| 7.7 | Build verification — 0 errors | ✅ |

---

## Phase 8 — UX: Guided Beginner Flow + Organized Advanced Shell
> Full spec: completed in iterative implementation slices across beginner and advanced page groups

| # | Task | Status |
|---|------|--------|
| 8.1 | Add mode-aware route policy and route view so saved mode controls shell access | ✅ |
| 8.2 | Update login, legacy redirects, and beginner wizards to return to mode-aware homes | ✅ |
| 8.3 | Redesign beginner home, settings, and getting-started pages around a guided first-run flow | ✅ |
| 8.4 | Redesign beginner topic, consumer, schema, platform, and reliability pages with task-focused guidance and explicit advanced handoffs | ✅ |
| 8.5 | Add shared beginner visual patterns in `app.css` and shared cards for metrics, quick actions, and task difficulty | ✅ |
| 8.6 | Add advanced workspace-map and admin-hero orientation patterns across Streams, Reliability, Monitoring, Platform, Cluster, and Admin landing pages | ✅ |
| 8.7 | Build verification plus browser review of beginner mode, grouped sidebar navigation, and top-level admin pages | ✅ |

---

## Phase 9 — UX: Advanced Page Consistency Pass
> Full spec: completed in iterative implementation slices across remaining advanced landing and detail routes

| # | Task | Status |
|---|------|--------|
| 9.1 | Normalize cluster, tenant, storage, and security landing/detail pages to the shared admin hero shell | ✅ |
| 9.2 | Normalize tools pages (`Diagnostics`, `Import / Export`) to the shared admin hero shell | ✅ |
| 9.3 | Normalize streams top-level work pages (`Messages`, `Schema Registry`) to the shared admin hero shell | ✅ |
| 9.4 | Normalize monitoring pages (`Observability`, `Alert Rules`) to the shared admin hero shell | ✅ |
| 9.5 | Normalize topic, schema, and consumer detail/list routes to the shared admin hero shell | ✅ |
| 9.6 | Normalize connector and function detail routes to the shared admin hero shell | ✅ |
| 9.7 | Normalize dashboard overview and topology routes to the shared admin hero shell while preserving workspace-map and cluster controls | ✅ |
| 9.8 | Normalize the first-run setup wizard to a shared guided setup shell through `SetupLayout` | ✅ |
| 9.9 | Focused build verification and targeted browser review of updated advanced and setup routes | ✅ |
| 9.10 | Redesign the admin login route into a guided beginner-first entry flow with setup handoff | ✅ |
| 9.11 | Redesign setup steps 2–4 into guided beginner-first onboarding pages with route-aware progress, local draft review fallback, and friendly transport-error handling | ✅ |

> Validation note: browser structure checks passed for the updated top-level routes, dashboard routes, consumer list, setup wizard steps 1–4, and admin login. In direct local web-only runs, the existing `apiservice` name-resolution failure still blocks live backend calls, but setup/login now fail soft and the review step renders locally captured wizard choices instead of crashing or showing a misleading loading state.

---

## Phase 10 — UX: Settings Persistence + Dashboard Hub Simplification
> Full spec: [phase-10-settings-persistence-and-dashboard-hubs.md](phase-10-settings-persistence-and-dashboard-hubs.md)

| # | Task | Status |
|---|------|--------|
| 10.1 | Persist beginner demo-mode state in browser storage | ✅ |
| 10.2 | Bind `BeginnerSettings` mode and status copy to saved state | ✅ |
| 10.3 | Reload persisted demo state in `DemoModeBanner` | ✅ |
| 10.4 | Replace widget-heavy dashboard landing page with cluster snapshot + node inventory + workspace links | ✅ |
| 10.5 | Focused web-project build validation | ✅ |
| 10.6 | Browser review of settings persistence and dashboard drill-down flow | ☐ |
| 10.7 | Review remaining top-level overview pages for any still-dense layouts | ✅ |
| 10.8 | Trim dense child overview pages (`Security`, `Storage`) into snapshot-first hubs | ✅ |
| 10.9 | Browser review of updated security/storage drill-down flow | ☐ |
| 10.10 | Remove unused dashboard widget-preference runtime after hub simplification | ✅ |
| 10.11 | Trim busy second-tier monitoring operator pages (`Metrics`, `Observability`) into snapshot-first layouts | ✅ |
| 10.12 | Browser review of updated monitoring operator flow and collapsed detail sections | ☐ |
| 10.13 | Trim busy cluster detail route (`NodeDetail`) into snapshot-first layout with collapsible operator sections | ✅ |
| 10.14 | Browser review of updated node-detail flow and collapsed cluster sections | ☐ |

---

## Change log
| Date | Who | Change |
|------|-----|--------|
| 2026-05-03 | Copilot | Initial plan created from codebase audit |
| 2026-05-03 | Copilot | Added Phases 5–7: UX/Beginner-default, Nav reorganization, Layout polish |
| 2026-05-03 | Copilot | Added Phase 8 to capture mode-aware routing, guided beginner pages, and advanced shell organization work already completed |
| 2026-05-03 | Copilot | Added Phase 9 to capture the remaining advanced landing/detail page consistency pass and its validation status |
| 2026-05-04 | Copilot | Recorded completion of setup wizard steps 2–4 polish, local review fallback, and soft-fail setup/auth transport handling |
| 2026-05-05 | Copilot | Added Phase 10 for settings persistence and dashboard hub simplification, with browser-review follow-up left open |
| 2026-05-05 | Copilot | Recorded the follow-up trim of Security and Storage landing pages after reviewing the remaining overview routes |
| 2026-05-05 | Copilot | Removed the dead dashboard widget-preference service, DI registration, and helper models after the overview hub rewrite |
| 2026-05-05 | Copilot | Trimmed the Metrics and Observability operator pages so heavy detail now sits behind expandable sections instead of loading all at once |
| 2026-05-05 | Copilot | Trimmed the Node Detail cluster page so config, storage, activity, and partition detail sit behind expandable sections below a node snapshot |
