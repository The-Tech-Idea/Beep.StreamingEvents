# Enhancement Plan: Beep.StreamingEvents

## Date: 2026-04-11

## Executive Summary

This document defines a phased enhancement plan to transform Beep.StreamingEvents from an in-memory development prototype into a production-grade, file-persisted event streaming platform with a polished user experience. The plan covers storage persistence, real-time data accuracy, UX improvements, and node/cluster management.

---

## Phase 1: Fix Broken Pages & Basic Functionality

**Goal:** Fix all currently broken navigation and features identified in `fixplan.md`.

**Duration:** 1-2 days

### 1.1 Create `/metrics` Page
- Create `Components/Pages/Metrics/MetricsDashboard.razor` with `@page "/metrics"`
- Use existing Fluxor `Store.Metrics` state (`MetricsState`, `LoadCurrentMetricsAction`, `LoadMetricSeriesAction`)
- Display time-series charts using `TimeSeriesChart`, `ThroughputChart`, `LagAreaChart`
- Show per-topic metrics, node metrics, throughput trends
- Add auto-refresh timer

### 1.2 Fix `/messages` Page
- Add `@page "/messages"` to `MessageBrowser.razor` alongside existing `@page "/messages/{TopicName}"`
- Make `TopicName` optional with topic selector dropdown when not provided
- Load topic list from API on page init

### 1.3 Create `/security` Landing Page
- Create `Components/Pages/Security/SecurityOverviewPage.razor` with `@page "/security"`
- Display summary cards linking to Users, API Keys, Audit Log, Auth Config

### 1.4 Fix Topic Creation Dialog
- Replace inline `<CreateTopicDialog>` rendering with `IDialogService` pattern
- Inject `IDialogService` into `TopicList.razor.cs`
- Update `CreateTopicDialog.razor.cs` to use `DialogService.Close()` instead of custom `OnClose`
- Remove `_showCreateDialog` state

### Deliverables
- All nav links in `NavMenu.razor` navigate to working pages
- Create Topic button opens a proper modal dialog
- Messages page works with topic selector

---

## Phase 2: File-Based Storage (Replace In-Memory Defaults)

**Goal:** Make `FileBasedStorageProvider` the default storage backend instead of `InMemoryStorageProvider`, ensuring data persists across restarts like Kafka.

**Duration:** 3-5 days

### 2.1 Understand Current Storage Architecture

**Why it is in-memory today:**
- `BeepStreamRuntimeFactory.Create()` (line 149) defaults to `InMemoryStorageProvider` when `options.StorageProvider` is null
- `BeepStreaming.CreateInMemory()` explicitly creates `InMemoryBrokerAdapter`
- All supporting stores (checkpoint, event, offset, DLQ, outbox, schema, etc.) default to in-memory implementations
- `FileBasedStorageProvider` exists at `Providers/File/FileBasedStorageProvider.cs` but is NOT the default
- `FileProviderFactory` exists but is only used when explicitly configured via `BeepStreamConfigFile`

**Current storage providers available:**
| Provider | File | Purpose |
|----------|------|---------|
| `InMemoryStorageProvider` | `Providers/InMemory/InMemoryStorageProvider.cs` | RAM-only, lost on restart |
| `FileBasedStorageProvider` | `Providers/File/FileBasedStorageProvider.cs` | Kafka-style file segments on disk |
| `StorageBackedBrokerAdapter` | `Storage/StorageBackedBrokerAdapter.cs` | Wraps any `IStreamStorageProvider` as broker |
| `TieredReadRouter` | `Storage/TieredReadRouter.cs` | Routes reads across hot/warm/cold tiers |
| `FileSystemObjectStore` | `Storage/FileSystemObjectStore.cs` | File-based blob/object store |

### 2.2 Make File-Based Storage the Default

**Changes to `BeepStreamRuntimeFactory.cs`:**
- Line 149: Replace `new InMemoryStorageProvider()` with `new FileBasedStorageProvider(config)` where config specifies a data directory
- Add `BeepStreamConfigFile` parameter or environment variable for data directory path
- Default data directory: `%APPDATA%/BeepStreaming/data` (Windows) or `~/.beep-streaming/data` (Linux/macOS)

**Changes to `BeepStreaming.cs`:**
- `CreateSingleNode()` should default to `FileBasedStorageProvider` instead of `InMemoryBrokerAdapter`
- Keep `CreateInMemory()` as explicit opt-in for testing/dev

**Changes to supporting stores:**
All these currently default to in-memory and need file-backed alternatives:
| Store | Current Default | Needed File-Backed Version |
|-------|----------------|---------------------------|
| `ICheckpointStore` | `InMemoryCheckpointStore` | File-based checkpoint store |
| `IEventStore` | `InMemoryEventStore` | File-based event store |
| `IOffsetSeeker` | `InMemoryOffsetSeeker` | File-based offset store |
| `IIdempotencyStore` | `InMemoryIdempotencyStore` | File-based idempotency store |
| `IOutboxStore` | `InMemoryOutboxStore` | File-based outbox store |
| `IDeadLetterWriter` | `InMemoryDeadLetterWriter` | File-based DLQ store |
| `ISchemaRegistry` | `InMemorySchemaRegistry` / `InMemoryStreamSchemaRegistry` | File-based schema registry |
| `ISagaStateStore` | `InMemorySagaStateStore` | File-based saga store |
| `ITenantStreamRegistry` | `InMemoryTenantRegistry` | File-based tenant registry |
| `ISnapshotStore` | `InMemorySnapshotStore` | File-based snapshot store |
| `IDistributedLock` | `InMemoryDistributedLock` | File-based distributed lock |
| `ILeaderElection` | `InMemoryLeaderElection` | File-based leader election |

### 2.3 Implement File-Backed Stores

Create file-backed implementations in `Providers/File/Stores/`:
- `FileCheckpointStore.cs`
- `FileEventStore.cs`
- `FileOffsetSeeker.cs`
- `FileIdempotencyStore.cs`
- `FileOutboxStore.cs`
- `FileDeadLetterWriter.cs`
- `FileSchemaRegistry.cs`
- `FileSagaStateStore.cs`
- `FileTenantRegistry.cs`
- `FileSnapshotStore.cs`
- `FileDistributedLock.cs`
- `FileLeaderElection.cs`

Each should:
- Use a configurable base directory
- Serialize to JSON files
- Support concurrent access (file locks or append-only patterns)
- Handle corruption recovery

### 2.4 Configuration System

Create `BeepStreamConfigFile` support for:
```json
{
  "storage": {
    "provider": "file",
    "dataDirectory": "./data/beep-streaming",
    "segmentSizeBytes": 1073741824,
    "maxSegmentsPerPartition": 100,
    "flushIntervalMs": 1000
  },
  "tieredStorage": {
    "enabled": false
  }
}
```

### 2.5 Migration Path
- Add startup migration: if existing in-memory data exists, offer export to file storage
- Add `BeepStreaming.CreateFromFile()` factory method
- Ensure `BeepStreaming.CreateInMemory()` still works for testing

### Deliverables
- Default node creation uses file-based storage
- Data persists across application restarts
- All stores have file-backed implementations
- Configuration file support for storage settings
- `CreateInMemory()` still available for testing

---

## Phase 3: Real-Time Data Accuracy (Overview Page)

**Goal:** Fix the Overview page to show current, live data instead of stale/cached values.

**Duration:** 2-3 days

### 3.1 Investigate Data Flow

**Current architecture:**
- `Overview.razor` uses Fluxor state: `IState<ClusterState>` and `IState<MetricsState>`
- `ClusterEffects.cs` dispatches `LoadClusterAction` → calls `AdminClient.GetClusterSummaryAsync()`
- `MetricsEffects.cs` dispatches `LoadCurrentMetricsAction` → calls `AdminClient.GetCurrentMetricsAsync()`
- `AdminLayout.razor` connects SignalR hub for push updates (metrics, node status, DLQ alerts, schema alerts)
- Overview refreshes on a timer (`UiConstants.ChartRefreshMs`) but may not be receiving push updates

### 3.2 Fix SignalR Push Updates

**Issues to investigate:**
- SignalR connection established in `AdminLayout.OnInitializedAsync()` but data may not flow to Fluxor state
- `StreamingHubService` subscribes to metrics/node/DLQ/schema groups but effects may not listen to hub events
- Overview timer may fire before initial data loads, showing empty state

**Fixes:**
1. Ensure SignalR hub push events dispatch Fluxor actions that update `ClusterState` and `MetricsState`
2. Add loading indicators that properly reflect data-fetching state
3. Ensure `LoadClusterAction` and `LoadCurrentMetricsAction` fire on page mount AND on SignalR push events
4. Add error handling with retry logic for failed API calls
5. Ensure `RefreshNow()` actually triggers a fresh API call, not just state change

### 3.3 Add Real-Time Indicators

- Add "Last updated: X seconds ago" timestamp with color coding (green < 5s, yellow < 30s, red > 30s)
- Add connection status indicator for SignalR
- Add "Fetching data..." skeleton loaders instead of empty values
- Add auto-reconnect logic for SignalR disconnections

### 3.4 API Layer Verification

- Verify `StreamingAdminHttpClient` endpoints return correct data
- Verify `StreamingAdminService` on the API side reads from the correct storage (file-based, not in-memory)
- Ensure API service is wired to the same runtime as the node (not a separate in-memory instance)

### Deliverables
- Overview page shows live, current data
- SignalR push updates work correctly
- Proper loading/error states
- Auto-reconnect on SignalR disconnection
- Data accuracy verified end-to-end

---

## Phase 4: Node & Cluster Management UX

**Goal:** Create intuitive workflows for creating, configuring, and managing nodes and clusters.

**Duration:** 3-5 days

### Information Architecture Decision

**Topics are the primary user-facing entity. Nodes are infrastructure.**

Most users think: "I need a topic for orders" — the system should automatically assign partitions to available nodes.
Cluster admins think: "Node 3 is overloaded" — they need to see which topics/partitions are hosted and rebalance.

**Workflow design:**
- Topics page = default entry point (logical, user-facing)
- Nodes page = infrastructure management (admin-facing)
- Topology view = bridges both (shows topic → node mapping visually)
- Topic detail shows "Hosted on: Node 1 (Leader), Node 2, Node 3"
- Node detail shows "Hosting: orders-events (P0, P1), user-activity (P2)"

### 4.1 Node Creation Wizard with Validation

**Current state:** `RegisterNodeDialog.razor` and `DiscoverNodesDialog.razor` exist but may not integrate well with cluster management.

**Improvements:**
1. Create a guided "Add Node" wizard with 4 steps and real-time validation at each step:
   - Step 1: Choose node type (Broker, Controller, Gateway) — validates quorum, minimum brokers
   - Step 2: Configure storage (File, Azure Blob, AWS S3, Local) — validates path, disk space, permissions, connection strings
   - Step 3: Network settings (host, port, seeds) — validates DNS, port availability, seed reachability, version compatibility, replication factor
   - Step 4: Review and create — pre-flight checks: full connectivity, cluster capacity, storage compatibility, network latency, clock sync
2. Post-creation validation: verify node appears in cluster, health responds, test publish/consume, storage accessible
3. Show validation results inline with ✓/✗/⚠ icons and descriptive error messages
4. Disable "Next" button until all validations pass for current step

### 4.2 Cluster Topology View

**Current state:** `NodeList.razor` shows a table of nodes.

**Improvements:**
1. Add visual cluster topology diagram showing:
   - Nodes as boxes with status indicators
   - Partition assignments per node
   - Leader/follower relationships
   - Network connections between nodes
2. Add cluster health summary with actionable alerts
3. Add "Add Node" button directly on topology view

### 4.3 Node Detail Page

Create `Components/Pages/Cluster/NodeDetail.razor` (`/cluster/nodes/{NodeId}`):
- Node configuration viewer/editor
- Storage usage and health
- Partition assignments
- Metrics (CPU, memory, disk, network)
- Log viewer
- Actions: restart, decommission, reassign partitions

### 4.4 Cluster Configuration Page

Create `Components/Pages/Cluster/ClusterConfig.razor` (`/cluster/config`):
- Cluster name, replication factor, min ISR
- Auto leader election settings
- Default topic configurations
- Storage provider settings
- Backup/restore configuration

### Deliverables
- Guided node creation wizard with full per-step validation
- Visual cluster topology view
- Node detail pages with full management
- Cluster configuration page
- Real-time node status updates via SignalR
- Node connectivity validation before adding to cluster

### 4.5 Expand Demo.Node Examples

**Current state:** `Beep.StreamingEvents.Demo.Node/Program.cs` is a single 798-line file with 3 role-based producers and 6 topic streams.

**Problem:** Only covers basic e-commerce/IoT/analytics patterns. No examples for schema registry, DLQ, sagas, outbox, connectors, geo-replication, or functions. No Docker Compose or easy spin-up.

**New examples to create** (each as separate `Program.cs` in `Examples/` subdirectory):

| # | Example | What It Shows |
|---|---------|---------------|
| 1 | SingleNode | Minimal node, file storage, 1 topic — "hello world" of Beep |
| 2 | ThreeNodeCluster *(refactor current)* | 3 nodes sharing data dir, cross-process pub/sub |
| 3 | SchemaRegistry | Schema validation, evolution (compatible vs breaking) |
| 4 | DlqRetry | Bad messages → DLQ → reprocessor → retry pipeline |
| 5 | SagaPattern | Order→Payment→Inventory→Shipping with compensating transactions |
| 6 | OutboxPattern | DB write + event publish in single transaction |
| 7 | Connectors | Source connector (file→topic) + sink connector (topic→file) |
| 8 | GeoReplication | Two clusters with replication policy |
| 9 | Functions | Deploy transform, filter, aggregate functions |

**Shared infrastructure:**
- `Demo.Node/Shared/` — `DemoNodeBase.cs`, `DemoPayloads.cs`, `DemoConsole.cs`, `DemoConfig.cs`
- `Demo.Node/config/` — 7+ sample JSON configs for all examples
- `Demo.Node/docker/` — Docker Compose files (single, cluster, full)
- `Demo.Node/README.md` — Example descriptions and run instructions
- Node connectivity validation before adding to cluster

### 4.5 Expand Demo.Node Examples

**Current state:** `Beep.StreamingEvents.Demo.Node/Program.cs` is a single 798-line file with 3 role-based producers and 6 topic streams.

**Problem:** Only covers basic e-commerce/IoT/analytics patterns. No examples for schema registry, DLQ, sagas, outbox, connectors, geo-replication, or functions. No Docker Compose or easy spin-up.

**New examples to create** (each as separate `Program.cs` in `Examples/` subdirectory):

| # | Example | What It Shows |
|---|---------|---------------|
| 1 | SingleNode | Minimal node, file storage, 1 topic — "hello world" of Beep |
| 2 | ThreeNodeCluster *(refactor current)* | 3 nodes sharing data dir, cross-process pub/sub |
| 3 | SchemaRegistry | Schema validation, evolution (compatible vs breaking) |
| 4 | DlqRetry | Bad messages → DLQ → reprocessor → retry pipeline |
| 5 | SagaPattern | Order→Payment→Inventory→Shipping with compensating transactions |
| 6 | OutboxPattern | DB write + event publish in single transaction |
| 7 | Connectors | Source connector (file→topic) + sink connector (topic→file) |
| 8 | GeoReplication | Two clusters with replication policy |
| 9 | Functions | Deploy transform, filter, aggregate functions |

**Shared infrastructure:**
- `Demo.Node/Shared/` — `DemoNodeBase.cs`, `DemoPayloads.cs`, `DemoConsole.cs`, `DemoConfig.cs`
- `Demo.Node/config/` — 7+ sample JSON configs for all examples
- `Demo.Node/docker/` — Docker Compose files (single, cluster, full)
- `Demo.Node/README.md` — Example descriptions and run instructions

---

## Phase 5: UX Polish & User Friendliness

**Goal:** Make all pages intuitive, responsive, and production-ready.

**Duration:** 4-6 days

### 5.1 Navigation Restructuring

**Current navigation:**
```
CLUSTER: Overview, Nodes, Local Runtime, Topics, Consumer Groups, Messages, Schema Registry
RELIABILITY: Dead Letter Queue, Sagas, Outbox
MONITORING: Metrics, Observability
ADMIN: Tenants, Storage, Security & ACL
PLATFORM: Connectors, Geo-Replication, KV/Object Store, Rate Limits, BeepQL Console, Functions, Encryption Keys
```

**Proposed navigation:**
```
DASHBOARD
  Overview (cluster health, throughput, key metrics)
  Topology (visual node/partition map)

STREAMS
  Topics (list, create, detail with partitions/messages)
  Messages (browse by topic, produce, live tail)
  Consumer Groups (list, detail, reset offsets)
  Schema Registry (list, register, compatibility)

RELIABILITY
  Dead Letter Queue (browse, replay, purge)
  Sagas (track, compensate)
  Outbox (monitor, retry)

MONITORING
  Metrics (historical charts, trends)
  Observability (real-time, capabilities, alerts)
  Alert Rules (create, manage, mute)

PLATFORM
  Connectors (source/sink, configure)
  Functions (deploy, manage)
  BeepQL Console (query, continuous queries)
  Geo-Replication (clusters, policies)
  KV / Object Store (buckets, objects)

ADMIN
  Tenants (create, manage, quotas)
  Rate Limits & Quotas (configure per tenant/client)
  Storage (providers, migration, backup/restore)
  Security & ACL (users, roles, API keys, audit)
  Encryption Keys (generate, rotate)
  Cluster Config (settings, node management)
```

### 5.2 Page-Specific Improvements

**Topics Page:**
- Add visual partition distribution chart
- Show topic creation success with link to detail
- Add bulk delete with confirmation
- Add topic config editor in detail view

**Messages Page:**
- Add message viewer with JSON formatting/highlighting
- Add message filtering by key, headers, time range
- Add live tail with auto-scroll
- Add message producer with template support

**Consumer Groups Page:**
- Add lag visualization per partition
- Add group state timeline
- Add offset reset with preview

**Dashboard/Overview:**
- Add customizable dashboard widgets
- Add time range selector (5m, 1h, 24h, 7d)
- Add export/share dashboard
- Add alert threshold configuration

### 5.3 General UX Improvements

1. **Loading States:** Replace empty states with skeleton loaders on all pages
2. **Error Handling:** Add consistent error banners with retry actions
3. **Confirmation Dialogs:** Add for all destructive operations (delete, purge, decommission)
4. **Success Notifications:** Add toast notifications for successful operations
5. **Search & Filter:** Add to all list pages with saved filters
6. **Pagination:** Consistent across all tables with page size options
7. **Responsive Design:** Ensure all pages work on tablets and smaller screens
8. **Dark Mode:** Ensure MudBlazor theme toggle works on all pages
9. **Keyboard Shortcuts:** Add for common actions (refresh, search, create)
10. **Export:** Add CSV/JSON export for tables and metrics

### 5.4 Onboarding & Help

1. **Setup Wizard:** Improve the existing setup wizard (`WizardStep1-4.razor`)
2. **Tooltips:** Add context-sensitive help on complex configurations
3. **Empty States:** Add helpful "get started" content on empty pages
4. **Documentation Links:** Add links to docs from each section
5. **Demo Mode:** Add ability to populate demo data for exploration

### Deliverables
- Restructured navigation matching user mental model
- Improved loading, error, and empty states across all pages
- Consistent UX patterns (search, filter, pagination, confirmations)
- Visual improvements (charts, topology, dashboards)
- Onboarding help and documentation

---

## Phase 6: Production Hardening

**Goal:** Ensure the system is production-ready with proper monitoring, backup, and recovery.

**Duration:** 3-5 days

### 6.1 Backup & Restore
- Ensure backup/restore works with file-based storage
- Add scheduled backup configuration
- Add backup verification
- Add point-in-time restore

### 6.2 Monitoring & Alerting
- Add system health checks (disk space, memory, connection pool)
- Add configurable alert thresholds
- Add alert notification channels (webhook, email)
- Add alert history and acknowledgment

### 6.3 Performance
- Add connection pooling for HTTP clients
- Add response caching for frequently-read data
- Optimize large table rendering (virtualization)
- Add performance metrics endpoint

### 6.4 Security
- Ensure all API endpoints require authentication
- Add role-based access control enforcement
- Add audit logging for all admin operations
- Add API key rotation workflow

### Deliverables
- Production-ready backup/restore
- Comprehensive monitoring and alerting
- Performance optimizations
- Security hardening

---

## Phase Dependencies

```
Phase 1 (Fix Broken Pages)
    └── Phase 2 (File-Based Storage)
        └── Phase 3 (Real-Time Data)
            └── Phase 4 (Node Management)
                └── Phase 5 (UX Polish)
                    └── Phase 6 (Production Hardening)
```

Phase 1 can start immediately. Phase 2 should be prioritized as it affects all data operations. Phases 3-6 can overlap where dependencies allow.

---

## Risk Assessment

| Risk | Impact | Mitigation |
|------|--------|------------|
| File-based storage not performant enough | High | Benchmark early; add async I/O; consider memory-mapped files |
| SignalR push architecture incompatible with Fluxor | Medium | Design hub-to-Fluxor bridge carefully; fallback to polling |
| Navigation restructuring breaks existing bookmarks | Low | Keep old routes as redirects |
| Large scope causes delays | Medium | Deliver each phase independently; test incrementally |

---

## Estimated Total Effort

| Phase | Duration | Effort |
|-------|----------|--------|
| Phase 1: Fix Broken Pages | 1-2 days | 4-8 hours |
| Phase 2: File-Based Storage | 3-5 days | 24-40 hours |
| Phase 3: Real-Time Data | 2-3 days | 16-24 hours |
| Phase 4: Node Management | 4-6 days | 32-48 hours |
| Phase 5: UX Polish | 4-6 days | 32-48 hours |
| Phase 6: Production Hardening | 3-5 days | 24-40 hours |
| **Total** | **17-27 days** | **132-208 hours** |
