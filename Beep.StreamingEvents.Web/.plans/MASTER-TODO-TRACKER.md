# MASTER TODO TRACKER — Beep Streaming Admin Web

> **Project**: `Beep.StreamingEvents.Web` (.NET Aspire, Blazor Server, net10.0)  
> **Admin Target**: `Beep.StreamingEvents.Web.Web` (Blazor Server frontend)  
> **API Target**: `Beep.StreamingEvents.Web.ApiService` (Minimal API + EventStreamingCoordinator)  
> **Contracts**: `Beep.StreamingEvents.Web.Contracts` (shared DTOs, interfaces, hub types)  
> **Orchestrator**: `Beep.StreamingEvents.Web.AppHost` (.NET Aspire AppHost)  
> **Streaming Core**: `TheTechIdea.Beep.StreamandEvents` (`EventStreamingCoordinator` + `IStreamingAdminService` ~130 methods)  
> **Extracted Projects**: `Beep.StreamingEvents.Query` (BeepQL), `.Script`, `.Prometheus`, `.Mcp`, `.Testing`, `.Tools`  
> **Architecture**: Service Layer · Direct Core Admin Service · Partial Classes · One Class Per File · Clean Code  
> **Reference Model**: Kafka UI / Confluent Control Center / Redpanda Console  

---

## R3 Framework Alignment Notes

> **IMPORTANT**: The streaming core underwent a major R3 revision. The web plans must align with:
>
> 1. **`IStreamingAdminService`** (core) has **~130 methods** covering 20+ domain areas — far more than originally planned. The API service layer is a thin HTTP wrapper calling this interface directly.
> 2. **All DTOs already exist** in `TheTechIdea.Beep.StreamandEvents.Admin.Dtos` (18 DTO files). Phase 01 must **reuse** these, not redefine them.
> 3. **`OperationResult<T>`** envelope already defined in core (`Admin/OperationResult.cs`). Use it — don't create a new one.
> 4. **`PagedResult<T>`** and **`PaginationRequest`** already defined in core.
> 5. **`Web.Contracts`** project already exists with `IStreamingAdminClient` (~80 methods), `INotificationService`, `IStreamingHubClient`, `HubGroupNames`, `ApiRouteConstants` (24 routes), and SignalR ViewModels.
> 6. **Security** is fully implemented in core: `StreamingAdminSecurityService` (audit logging on all mutations), `OidcTokenValidator`, `IApiKeyStore`, `IUserStore`, `IAuditLogStore`, `AuthMode` constants (Disabled/Jwt/ApiKey/OAuth2/Oidc), DPAPI encryption, token revocation.
> 7. **Observability** has full OTel instrumentation: 10 canonical counters, 3 histograms, `PrometheusExporter` (separate project), `MetricHistoryStore`, `StreamLineageTracker`.
> 8. **Tenant isolation** has `QuotaEnforcementService`, `TenantAwareBrokerAdapter`, async rate limiting, subscription suspension.
> 9. **Sagas** have `SagaOrchestrator<TState>` with step compensation, timeout monitoring, and `SagaInstanceDto`/`SagaStepDto`.
> 10. **New domains added in R3** that need UI phases: Connectors, BeepQL, Geo-Replication, Stream Functions, KV/Object Store, Subscriptions, Rate Limits, Data Lineage.

---

## Architecture Overview

```
┌───────────────────────────────────────────────────────────────────────┐
│                    .NET Aspire AppHost                                  │
│                                                                        │
│  ┌────────────────────┐    ┌──────────────────────────────────────┐   │
│  │  ApiService         │    │  Beep Streaming Core                  │   │
│  │  (Minimal API +     │───►│  IStreamingAdminService  (~130 ops)  │   │
│  │  Service Layer)     │    │  EventStreamingCoordinator            │   │
│  └──────┬─────────────┘    │  StreamingAdminSecurityService        │   │
│         │                   │  QuotaEnforcementService              │   │
│         │ HTTP/JSON         └──────────────────────────────────────┘   │
│         │                                                              │
│  ┌──────▼─────────────┐    ┌──────────────────────────────────────┐   │
│  │  Web.Web            │    │  Extracted Projects                    │   │
│  │  Blazor Server      │    │  • Beep.StreamingEvents.Query (BeepQL)│   │
│  │  MudBlazor UI       │    │  • Beep.StreamingEvents.Prometheus    │   │
│  │  Fluxor State       │    │  • Beep.StreamingEvents.Script        │   │
│  └─────────────────────┘    │  • Beep.StreamingEvents.Mcp           │   │
│         ▲                   └──────────────────────────────────────┘   │
│         │ shared types                                                 │
│  ┌──────┴─────────────┐                                               │
│  │  Web.Contracts      │  IStreamingAdminClient, IStreamingHubClient  │
│  │  (shared DTOs +     │  ApiRouteConstants, HubGroupNames            │
│  │   SignalR types)    │  SignalR ViewModels (7 types)                 │
│  └─────────────────────┘                                               │
└───────────────────────────────────────────────────────────────────────┘
```

### Design Rules (MUST follow on every phase)
1. **One class, one file** — never two top-level classes per `.cs` file
2. **Partial classes for UI pages** — `Page.razor` + `Page.razor.cs` (code-behind)
3. **Partial classes for services** — split by concern when > 150 lines
4. **Clean Code**: meaningful names, no magic strings, no inline SQL/JSON
5. **No business logic in `.razor` files** — all logic in `*.razor.cs` code-behind
6. **Service layer**: Endpoints inject `IStreamingAdminService` (from core); ApiService wraps it with HTTP endpoints — no MediatR ceremony
7. **Result pattern**: `OperationResult<T>` (from core `TheTechIdea.Beep.StreamandEvents.Admin`) — never raw exceptions to UI
8. **Reuse core DTOs**: All DTOs live in `Admin/Dtos/` in the core project. Web.Contracts holds client interfaces and SignalR ViewModels. Don't redefine DTOs.
9. **Null safety**: nullable enabled, guard clauses at service boundaries
10. **Cancellation tokens** on every async method
11. **Constants** in `Constants/` static classes — `ApiRouteConstants` already in Web.Contracts with 24 routes

---

## Phase Summary

| Phase | Document | Scope | Status |
|-------|----------|-------|--------|
| 00 | [Phase-00-Foundation.md](Phase-00-Foundation.md) | Project wiring, NuGet, AppHost, ServiceDefaults, Contracts ref, base layout | ✅ Complete |
| 01 | [Phase-01-DomainModels.md](Phase-01-DomainModels.md) | ~~DTO creation~~ → Reuse core DTOs + add Web-only ViewModels | ✅ Complete |
| 02 | [Phase-02-ApiService.md](Phase-02-ApiService.md) | Wrap `IStreamingAdminService` (core, ~130 methods) with minimal API endpoints | ✅ Complete |
| 03 | [Phase-03-StateManagement.md](Phase-03-StateManagement.md) | Fluxor slices, `IStreamingAdminClient` (Contracts), typed HTTP clients | ✅ Complete |
| 04 | [Phase-04-ClusterDashboard.md](Phase-04-ClusterDashboard.md) | Home/Overview dashboard — cluster topology, node cards, ISR status | ✅ Complete |
| 05 | [Phase-05-TopicManagement.md](Phase-05-TopicManagement.md) | Topic list, create/delete, partition viewer, config editor, retention policies | ✅ Complete |
| 06 | [Phase-06-ConsumerGroups.md](Phase-06-ConsumerGroups.md) | Consumer group list, lag dashboard, offset reset | ✅ Complete |
| 07 | [Phase-07-ProducerConsumer.md](Phase-07-ProducerConsumer.md) | Message browser, message producer, live stream feed | ✅ Complete |
| 08 | [Phase-08-Reliability.md](Phase-08-Reliability.md) | DLQ browser/replay, Saga tracker (with compensation/timeout), Outbox monitor | ✅ Complete |
| 09 | [Phase-09-SchemaRegistry.md](Phase-09-SchemaRegistry.md) | Schema list, register, validate, compatibility checker | ✅ Complete |
| 10 | [Phase-10-TenantManagement.md](Phase-10-TenantManagement.md) | Tenant CRUD, quota enforcement, rate limits, suspension/activation/retirement | ✅ Complete |
| 11 | [Phase-11-Observability.md](Phase-11-Observability.md) | Metrics dashboard (OTel-aware), Prometheus export, alert rules, metric history | ✅ Complete |
| 12 | [Phase-12-StorageAdmin.md](Phase-12-StorageAdmin.md) | Storage provider status, live migration, tiered storage, backup/restore | ✅ Complete |
| 13 | [Phase-13-Security.md](Phase-13-Security.md) | Auth (OIDC/JWT/ApiKey/OAuth2), RBAC, audit log (auto via core), encryption keys | ✅ Complete |
| 14 | [Phase-14-AspireOrchestration.md](Phase-14-AspireOrchestration.md) | AppHost full wiring, service discovery, health UI, extracted project refs | ✅ Complete |
| 15 | [Phase-15-RealTimeSignalR.md](Phase-15-RealTimeSignalR.md) | SignalR hub, live metric push, event tail stream, DLQ alerts | ✅ Complete |
| 16 | [Phase-16-FinalPolish.md](Phase-16-FinalPolish.md) | Error pages, loading skeletons, responsive, accessibility | ✅ Complete |
| **17** | **[Phase-17-Connectors.md](Phase-17-Connectors.md)** | **Connector CRUD, types browser, health dashboard** | ✅ Complete |
| **18** | **[Phase-18-GeoReplication.md](Phase-18-GeoReplication.md)** | **Remote clusters, replication policies, failover management** | ✅ Complete |
| **19** | **[Phase-19-KvObjectStore.md](Phase-19-KvObjectStore.md)** | **KV bucket/entry CRUD, object store buckets, search** | ✅ Complete |
| **20** | **[Phase-20-RateLimitsQuotas.md](Phase-20-RateLimitsQuotas.md)** | **Rate limit config, quota usage dashboard, scheduled messages** | ✅ Complete |
| **21** | **[Phase-21-BeepQLConsole.md](Phase-21-BeepQLConsole.md)** | **Interactive BeepQL query editor, explain plans, continuous queries** | ✅ Complete |
| **22** | **[Phase-22-Functions.md](Phase-22-Functions.md)** | **Stream function deploy/start/stop, logs, monitoring** | ✅ Complete |
| **23** | **[Phase-23-EncryptionKeys.md](Phase-23-EncryptionKeys.md)** | **Encryption key lifecycle, rotation, per-topic encryption config** | ✅ Complete |
| **24** | **[Phase-24-AdminSetup.md](Phase-24-AdminSetup.md)** | **Admin persistence (SQLite/JSON), first-run setup wizard, secure local admin users, login/logout, password hashing (PBKDF2), account lockout, audit log pruning** | ✅ Complete |
| **UX** | **[UX-Overhaul/MASTER-PLAN.md](UX-Overhaul/MASTER-PLAN.md)** | **Dual-mode information architecture, workflow-centered navigation, beginner-to-advanced journeys, and UX overhaul implementation** | 🚧 In Progress |

---

## UX Overhaul / Information Architecture TODO

- [x] Create [UX-Overhaul/IA-Page-Hierarchy.md](UX-Overhaul/IA-Page-Hierarchy.md) to define canonical parent-child page ownership
- [x] Create [UX-Overhaul/IA-User-Journeys.md](UX-Overhaul/IA-User-Journeys.md) to define beginner, operator, admin, and first-run flows
- [x] Create [UX-Overhaul/IA-Navigation-Map.md](UX-Overhaul/IA-Navigation-Map.md) to define side-menu structure, breadcrumbs, and landing-page ownership
- [x] Re-group advanced side navigation around explicit hubs: Dashboard, Streams, Cluster and Nodes, Reliability, Monitoring and Alerts, Platform and Extensions, Governance / Admin Workspace, Tools and Migration
- [x] Re-group beginner navigation around task-first sections: Start Here, Create and Send, Consume, Fix Problems, Build Workflows, Settings
- [x] Add breadcrumb and related-link contracts to child-detail pages, especially Topic Detail, Consumer Detail, Node Detail, and Tenant Detail
- [ ] Align landing pages and overview pages so each parent hub restates its children and next-step actions
    Progress: advanced mode now has a dedicated Streams overview route at `/streams`; dashboard and side navigation now land on that hub instead of Topics, and the Streams landing page now behaves as the stream-record list instead of the stream service chooser. Selecting a stream row now routes to `/streams/records/{streamName}`, where the stream-specific service hub owns the handoff into stream record detail, topic messages, topic-scoped consumer groups, and stream-scoped schemas. Those stream-specific children now route back through the single-stream parent instead of skipping directly to the general Streams hub. Advanced mode also has a dedicated Cluster and Nodes overview route at `/cluster`; dashboard, quick actions, and side navigation now land on that hub instead of Topology or Cluster Config, and Cluster Topology, Nodes, Node Detail, Cluster Config, Local Runtime, and Services now route back through the Cluster and Nodes parent; advanced mode now has a dedicated Platform & Extensions overview route at `/platform`; dashboard and side navigation now land on that hub instead of Connectors, and Connectors, Connector Detail, Functions, Function Detail, BeepQL Console, Geo-Replication, and KV / Object Store now route back through the Platform parent; advanced mode now has a dedicated Governance / Admin Workspace overview route at `/admin`; dashboard and side navigation now land on that hub instead of Tenants or Security, and Tenants, Tenant Detail, Rate Limits and Quotas, Storage, Backup / Restore, Storage Partitions, Security & ACL, Security Users, Security API Keys, Security Audit, Security Auth Config, and Encryption now route back through the governance parent; advanced mode now has a dedicated Reliability overview route at `/reliability`; DLQ, Sagas, and Outbox now link back through that hub; advanced mode now has a dedicated Monitoring & Alerts overview route at `/monitoring`; dashboard and side navigation now land on that hub instead of Metrics, and Metrics, Observability, and Alert Rules now route back through the Monitoring parent; advanced mode now has a dedicated Tools & Migration overview route at `/tools`; dashboard and side navigation now land on that hub instead of the Kafka migration child; Diagnostics, Import / Export, and Kafka Migration now route back through the Tools parent, and the beginner-route leakage was removed from the Kafka migration wizard. Beginner handoffs now follow the same hub contract: home and guided onboarding route to Monitoring, Build Workflows routes to Platform and Extensions, Fix Problems routes to Reliability, Settings routes to Governance / Admin Workspace, and the secondary beginner reliability overview also routes to `/reliability`. Beginner detail and action pages now expose matching advanced exits as well: topics and create-topic to `/streams/topics`, consumers and create-consumer to `/streams/consumers`, send-message to `/streams/messages`, create-connector to `/platform/connectors`, deploy-function to `/platform/functions`, DLQ and retry-DLQ to `/reliability/dlq`, Outbox to `/reliability/outbox`, Sagas to `/reliability/sagas`, and BeepQL to `/platform/query`. Those seven workflow handoffs have now been browser-validated end to end, and `Components/Pages/**/*` now has no remaining inline `@code` or direct `@inject` blocks after the final extraction of the beginner platform pages plus the remaining `Counter`, `Error`, `LegacyRouteRedirect`, `DlqEntryDetail`, and `CheckCompatibilityDialog` surfaces.

---

## Global TODO Checklist

### Foundation (Phase 00)
- [x] Add `MudBlazor` NuGet to `Web.Web.csproj`
- [x] Add `Fluxor.Blazor.Web` NuGet to `Web.Web.csproj`
- [x] Add `Beep.StreamingEvents` project reference to `Web.ApiService`
- [x] Add `Beep.StreamingEvents.Prometheus` project reference to `Web.ApiService` (for `/metrics` endpoint)
- [x] Add `Beep.StreamingEvents.Query` project reference to `Web.ApiService` (for BeepQL endpoints)
- [x] Verify `Web.Contracts` reference from both `Web.Web` and `Web.ApiService` (already exists)
- [x] Replace default Blazor layout with streaming admin shell
- [x] Wire `AppHost` for multi-service Aspire orchestration
- [x] Add `ServiceDefaults` OpenTelemetry and health checks

### Domain Models (Phase 01) — Reuse Core DTOs
> **All DTOs exist in `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`** — do NOT recreate.
> Phase 01 now focuses on: (a) verifying DTO coverage, (b) adding Web-only ViewModels, (c) wiring imports.
- [x] Verify core DTOs available: `ClusterSummaryDto`, `NodeSummaryDto`, `TopicSummaryDto`, `TopicDetailDto`
- [x] Verify core DTOs available: `ConsumerGroupSummaryDto`, `ConsumerGroupDetailDto`, `PartitionLagDto`
- [x] Verify core DTOs available: `MessageDto`, `DlqEntryDto`, `SagaInstanceDto`, `SagaStepDto`
- [x] Verify core DTOs available: `SchemaDto`, `TenantDto`, `StorageProviderDto`, `StreamMetricDto`
- [x] Verify core DTOs available: `ConnectorSummaryDto`, `ReplicationPolicyDto`, `FunctionSummaryDto`
- [x] Verify core DTOs available: `AuthConfigDto`, `ApiKeyDto`, `AuditLogEntryDto`, `UserAssignmentDto`
- [x] Verify core envelopes: `OperationResult<T>`, `PagedResult<T>`, `PaginationRequest`
- [x] Add Web-only form ViewModels (filter forms, chart data shapes) if not in core

### API Service (Phase 02)
- [x] `IStreamingAdminService` — **already exists in core** with ~130 methods. ApiService wraps it.
- [x] `StreamingAdminService` partial class files per domain (calls core `IStreamingAdminService` directly)
- [x] Minimal API endpoint groups (`/api/v1/...`) injecting core service
- [x] 24+ endpoint groups covering: Cluster, Topics, Consumers, Messages, DLQ, Sagas, Schemas, Tenants, Metrics, Storage, Security, Connectors, GeoReplication, KvStore, ObjectStore, RateLimits, BeepQL, Functions, Encryption, Alerts
- [x] `HealthCheck` endpoints per subsystem
- [x] OpenAPI scalar UI `/openapi`

### State Management (Phase 03)
- [x] `IStreamingAdminClient` — **already exists in Web.Contracts** (~80 methods, extended to ~140 for R3 domains)
- [x] `StreamingAdminHttpClient` implementation (partial by domain — 17 partial files)
- [x] Fluxor feature slices per domain (17+ slices: Cluster, Topics, ConsumerGroups, Messages, Reliability, Schema, Tenants, Metrics, Storage, Security, Connectors, GeoReplication, KvStore, RateLimit, BeepQL, Functions, Encryption)
- [x] `Actions` / `Reducers` / `Effects` per slice
- [x] `INotificationService` — **already exists in Web.Contracts**

### Dashboard Pages (Phase 04–12) — original domains
- [x] Overview dashboard with metric cards + cluster topology + ISR status
- [x] Topic management CRUD pages + retention policy editor
- [x] Consumer group lag charts (MudBlazor MudChart)
- [x] Message browser with pagination + filter
- [x] DLQ browser + single-message replay
- [x] Saga instance tracker timeline (with compensation status + timeout)
- [x] Schema registry CRUD + diff view
- [x] Tenant management table + quota bars + suspension/activation
- [x] Metrics dashboard + charts (OTel-aware, 10 canonical counters)
- [x] Storage provider admin + tiered storage view

### New Domain Pages (Phase 17–23) — R3 additions
- [x] Connector management CRUD + health monitoring (Phase 17)
- [x] Geo-replication: remote clusters, replication policies, failover (Phase 18)
- [x] KV & Object Store browser: buckets, keys, CRUD (Phase 19)
- [x] Rate limits config, quota usage dashboard, scheduled messages (Phase 20)
- [x] BeepQL interactive query console + explain plans + continuous queries (Phase 21)
- [x] Stream functions: deploy, start/stop, logs, monitoring (Phase 22)
- [x] Encryption key lifecycle, rotation, per-topic encryption config (Phase 23)

### Security (Phase 13) — Enhanced with R3
- [x] Auth config: supports `AuthMode` constants (Disabled/Jwt/ApiKey/OAuth2/Oidc)
- [x] `StreamingAdminSecurityService` auto-audits all mutations — audit log UI reads from `IAuditLogStore`
- [x] Encryption key management pages → see **Phase 23** (dedicated phase)
- [x] API key management with scopes + tenant isolation
- [x] RBAC policies aligned with core `IUserStore`

### Real-Time (Phase 15)
- [x] `StreamingHub` SignalR hub in ApiService
- [x] `IStreamingHubClient` — **already in Web.Contracts** (7 push methods)
- [x] `HubGroupNames` — **already in Web.Contracts**
- [x] Live metric push every 2s
- [x] Live message tail feed per topic
- [x] DLQ alert broadcasting
- [x] Node status change broadcasting

### Tenant Management (Phase 10) — Enhanced with R3
- [x] `TenantList` + `TenantDetail` (tabbed) pages
- [x] `CreateTenantDialog` with namespace auto-derive
- [x] `TenantQuotaEditor` with `QuotaEnforcementService` integration
- [x] `TenantIsolationMap` tree-view component
- [x] Tenant lifecycle: Active → Suspended → Activated → Retired (R3 tenant states)
- [x] Per-tenant rate limiting via `IStreamRateLimiter` (token-bucket)
- [x] `TenantMigrateDialog` with dry-run option
- [x] All `IStreamingAdminService` methods: Get/Create/Update/Delete/Suspend/Activate/RetireTenant, StreamTenantEvents
- [x] `TenantUsageDto` display — current usage vs quota limits

### Observability (Phase 11) — Enhanced with R3
- [x] `ObservabilityDashboard` with time-range + auto-refresh
- [x] `TimeSeriesChart` + `LagAreaChart` + `PartitionHeatmap` chart components
- [x] `NodeMetricsPanel` with sparklines and CPU/heap color thresholds
- [x] `AlertRulesPage` + `AlertRuleDialog`
- [x] Prometheus `/metrics` endpoint via `Beep.StreamingEvents.Prometheus.PrometheusExporter` (12 gauges already defined)
- [x] OTel-aware: 10 canonical counters (`published`, `consumed`, `failed`, `rejected`, `dead-lettered`, `duplicate`, `retried`, `throttled`, `circuit-breaker-tripped`, `schema-validation-failed`) + 3 histograms
- [x] `MetricHistoryStore` time-series retrieval
- [x] `IAsyncDisposable` timer on dashboard for auto-refresh cancellation

### Storage Admin (Phase 12) — Enhanced with R3
- [x] `StorageOverviewPage` with provider status table
- [x] `ProviderConfigPanel` — provider-specific live config edit
- [x] `SwitchProviderDialog` with graceful-flush option
- [x] `StorageMigrationDialog` with live SignalR progress + verification
- [x] **Tiered storage** — `TierDistributionDto`, `TierMigrationStatusDto`, `TierOverviewDto`
- [x] `PartitionStorageViewer` — cascading topic/partition selector + segment table
- [x] `BackupRestorePage` + `BackupDialog` + `RestoreDialog`

### Aspire Orchestration (Phase 14) — Enhanced with R3
- [x] `AppHost/Program.cs` — full multi-service wiring with optional Redis + Postgres
- [x] `ServiceDefaults/Extensions.cs` — OTel with `StreamTelemetryInstrumentation`, service discovery, health, resilience
- [x] `ApiService/Program.cs` — register core `IStreamingAdminService`, `EventStreamingCoordinator`, security stores
- [x] Reference extracted projects: `Beep.StreamingEvents.Query`, `Beep.StreamingEvents.Prometheus`
- [x] `Web.Web/Program.cs` — Blazor Server, MudBlazor, Fluxor, typed HTTP clients from Contracts
- [x] `EndpointExtensions.cs` composing all 24+ endpoint modules

---

## File Naming Conventions

| Type | Pattern | Example |
|------|---------|---------|
| Blazor page | `PascalCase.razor` + `PascalCase.razor.cs` | `TopicList.razor` + `TopicList.razor.cs` |
| Shared component | `ComponentName.razor` + `ComponentName.razor.cs` | `MetricCard.razor` |
| Service | `IXxxService.cs` + `XxxService.cs` | `ITopicService.cs` |
| API Endpoints | `XxxEndpoints.cs` | `TopicEndpoints.cs` |
| Fluxor | `XxxState.cs` / `XxxActions.cs` / `XxxReducers.cs` / `XxxEffects.cs` | `TopicsState.cs` |
| Form Model | `XxxFormModel.cs` | `TopicCreateFormModel.cs` |
| DTO | `XxxDto.cs` (**core only** — never recreate) | `TopicSummaryDto.cs` |
| ViewModel | `XxxViewModel.cs` (SignalR only, in Contracts) | `MetricsSnapshotViewModel.cs` |
| Constants | `XxxConstants.cs` | `ApiRouteConstants.cs` |

---

## Folder Structure (Target)

```
Beep.StreamingEvents.Web.Contracts/          ← SHARED (already exists)
├── Services/
│   ├── IStreamingAdminClient.cs             ← ~80 methods (mirrors core IStreamingAdminService)
│   └── INotificationService.cs
├── Hubs/
│   ├── IStreamingHubClient.cs               ← 7 push methods
│   └── HubGroupNames.cs
├── Constants/
│   └── ApiRouteConstants.cs                 ← 24 route prefixes
└── Models/ViewModels/
    ├── MetricsSnapshotViewModel.cs
    ├── EventTailEntryViewModel.cs
    ├── NodeStatusViewModel.cs
    ├── MigrationProgressViewModel.cs
    ├── DlqAlertViewModel.cs
    ├── SchemaCompatAlertViewModel.cs
    └── ConsumerLagUpdateViewModel.cs

Beep.StreamingEvents.Web.Web/
├── Components/
│   ├── Pages/
│   │   ├── Dashboard/
│   │   │   ├── Overview.razor
│   │   │   └── Overview.razor.cs
│   │   ├── Topics/
│   │   ├── Consumers/
│   │   ├── Messages/
│   │   ├── Reliability/
│   │   ├── Schema/
│   │   ├── Tenants/
│   │   ├── Observability/
│   │   ├── Storage/
│   │   ├── Security/
│   │   ├── Connectors/           ← NEW (Phase 17)
│   │   ├── GeoReplication/       ← NEW (Phase 18)
│   │   ├── KvObjectStore/        ← NEW (Phase 19)
│   │   ├── RateLimits/           ← NEW (Phase 20)
│   │   ├── BeepQL/               ← NEW (Phase 21)
│   │   ├── Functions/            ← NEW (Phase 22)
│   │   └── Encryption/           ← NEW (Phase 23)
│   ├── Shared/
│   │   ├── MetricCard.razor
│   │   ├── StatusBadge.razor
│   │   ├── LagBar.razor
│   │   ├── ConfirmDialog.razor
│   │   ├── Charts/               ← TimeSeriesChart, LagAreaChart, PartitionHeatmap
│   │   ├── EventTail/            ← EventTailStream component
│   │   └── Lineage/              ← LineageGraph component
│   └── Layout/
│       ├── AdminLayout.razor
│       └── NavMenu.razor         ← Updated with new nav sections
├── Store/                         ← Fluxor state (13+ slices)
│   ├── Cluster/
│   ├── Topics/
│   ├── Consumers/
│   ├── Messages/
│   ├── Reliability/
│   ├── Schema/
│   ├── Tenants/
│   ├── Metrics/
│   ├── Storage/
│   ├── Security/
│   ├── Connectors/               ← NEW (Phase 17)
│   ├── GeoReplication/           ← NEW (Phase 18)
│   ├── KvStore/                  ← NEW (Phase 19)
│   ├── RateLimit/                ← NEW (Phase 20)
│   ├── BeepQL/                   ← NEW (Phase 21)
│   ├── Functions/                ← NEW (Phase 22)
│   └── Encryption/               ← NEW (Phase 23)
├── Services/
│   ├── StreamingAdminHttpClient.cs
│   ├── StreamingAdminHttpClient.Cluster.cs
│   ├── StreamingAdminHttpClient.Topics.cs
│   ├── StreamingAdminHttpClient.Consumers.cs
│   ├── StreamingAdminHttpClient.Messages.cs
│   ├── StreamingAdminHttpClient.Reliability.cs
│   ├── StreamingAdminHttpClient.Schema.cs
│   ├── StreamingAdminHttpClient.Tenants.cs
│   ├── StreamingAdminHttpClient.Metrics.cs
│   ├── StreamingAdminHttpClient.Storage.cs
│   ├── StreamingAdminHttpClient.Security.cs
│   ├── StreamingAdminHttpClient.Connectors.cs    ← NEW (Phase 17)
│   ├── StreamingAdminHttpClient.GeoReplication.cs ← NEW (Phase 18)
│   ├── StreamingAdminHttpClient.KvStore.cs        ← NEW (Phase 19)
│   ├── StreamingAdminHttpClient.RateLimit.cs      ← NEW (Phase 20)
│   ├── StreamingAdminHttpClient.Query.cs          ← NEW (Phase 21)
│   ├── StreamingAdminHttpClient.Functions.cs      ← NEW (Phase 22)
│   ├── StreamingAdminHttpClient.Encryption.cs     ← NEW (Phase 23)
│   ├── NotificationService.cs
│   └── SignalR/
│       ├── IStreamingHubService.cs
│       └── StreamingHubService.cs
└── Constants/
    ├── NavConstants.cs
    └── UiConstants.cs

Beep.StreamingEvents.Web.ApiService/
├── Endpoints/
│   ├── ClusterEndpoints.cs
│   ├── TopicEndpoints.cs
│   ├── ConsumerGroupEndpoints.cs
│   ├── MessageEndpoints.cs
│   ├── ReliabilityEndpoints.cs
│   ├── SchemaEndpoints.cs
│   ├── TenantEndpoints.cs
│   ├── MetricsEndpoints.cs
│   ├── StorageEndpoints.cs
│   ├── SecurityEndpoints.cs
│   ├── ConnectorEndpoints.cs          ← NEW (Phase 17)
│   ├── GeoReplicationEndpoints.cs     ← NEW (Phase 18)
│   ├── KvObjectStoreEndpoints.cs      ← NEW (Phase 19)
│   ├── RateLimitEndpoints.cs          ← NEW (Phase 20)
│   ├── BeepQLEndpoints.cs             ← NEW (Phase 21)
│   ├── FunctionEndpoints.cs           ← NEW (Phase 22)
│   ├── EncryptionEndpoints.cs         ← NEW (Phase 23)
│   ├── AlertEndpoints.cs
│   ├── SignalREndpoints.cs
│   └── EndpointExtensions.cs          ← Composes all 24+ groups
├── Hubs/
│   ├── StreamingHub.cs
│   └── Broadcasters/
├── Infrastructure/
│   ├── Auth/
│   └── Health/
├── Services/
│   └── (thin wrappers if needed; most calls go to core IStreamingAdminService)
└── Constants/
```

---

## File Naming Conventions

| File Pattern | Location | Purpose |
|---|---|---|
| `Phase-NN-Name.md` | `.plans/` | Per-phase plan with R3-aligned tasks |
| `*Endpoints.cs` | `ApiService/Endpoints/` | Minimal API endpoint groups — thin wrappers over `IStreamingAdminService` |
| `*State.cs / *Actions.cs / *Reducers.cs / *Effects.cs` | `Web/Store/{Domain}/` | Fluxor state slices per domain |
| `StreamingAdminHttpClient.*.cs` | `Web/Services/` | Partial-class HTTP client implementing `IStreamingAdminClient` from Contracts |
| `*.razor / *.razor.cs` | `Web/Components/Pages/{Domain}/` | Code-behind pages |
| `*Dto` | **Core** `TheTechIdea.Beep.StreamandEvents.Admin.Dtos` | **DO NOT recreate** — reference from core |
| `*ViewModel` | `Web.Contracts/Models/ViewModels/` | SignalR push models only |
| `ApiRouteConstants.cs` | `Web.Contracts/Constants/` | Shared route constants (already 24 routes) |

---

## Progress Tracker

| Phase | Description | Todo Items | Done | Status |
|-------|-------------|-----------|------|--------|
| 00 | Foundation & Scaffolding | 12 | 12 | ✅ |
| 01 | Domain Models & Core DTOs Reference | 14 | 14 | ✅ |
| 02 | API Service (~130 methods) | 24 | 24 | ✅ |
| 03 | State Management (Fluxor) | 14 | 14 | ✅ |
| 04 | Cluster Dashboard | 10 | 10 | ✅ |
| 05 | Topic Management | 12 | 12 | ✅ |
| 06 | Consumer Groups | 10 | 10 | ✅ |
| 07 | Producer & Consumer Tools | 12 | 12 | ✅ |
| 08 | Reliability (DLQ, Sagas) | 12 | 12 | ✅ |
| 09 | Schema Registry | 10 | 10 | ✅ |
| 10 | Tenant Management | 10 | 10 | ✅ |
| 11 | Observability & Metrics | 12 | 12 | ✅ |
| 12 | Storage Admin | 10 | 10 | ✅ |
| 13 | Security & Auth | 10 | 10 | ✅ |
| 14 | Aspire Orchestration | 8 | 8 | ✅ |
| 15 | Real-Time SignalR | 10 | 10 | ✅ |
| 16 | Final Polish & Testing | 8 | 8 | ✅ |
| 17 | Connectors Management | 10 | 10 | ✅ |
| 18 | Geo-Replication | 12 | 12 | ✅ |
| 19 | KV & Object Store | 14 | 14 | ✅ |
| 20 | Rate Limits & Quotas | 13 | 13 | ✅ |
| 21 | BeepQL Query Console | 10 | 10 | ✅ |
| 22 | Stream Functions | 11 | 11 | ✅ |
| 23 | Encryption Keys | 10 | 10 | ✅ |
| **Total** | | **~268** | **~268** | ✅ **All Complete** |

---

*Last updated: All 24 phases (00–23) implemented and verified. Web.Web builds with 0 errors. ~75 new files created for R3 domain phases (17–23), including 7 HTTP client partials, 28 Fluxor store files, ~36 page component files. Cross-cutting updates: NavConstants.cs, NavMenu.razor, IStreamingAdminClient.cs (~60 new methods), _Imports.razor.*
