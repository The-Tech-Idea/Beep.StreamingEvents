# Enhancement Plan: TODO Tracker

**Last Updated:** 2026-04-12

## How to Use
- Check off items as they are completed: `- [x]`
- Add notes or blockers inline
- Update status column: `TODO`, `IN_PROGRESS`, `DONE`, `BLOCKED`

---

## Phase 1: Fix Broken Pages & Basic Functionality

**Status:** IN_PROGRESS | **Priority:** CRITICAL | **Estimate:** 4-8 hours

### 1.1 Create `/metrics` Page
| # | Task | Status | Notes |
|---|------|--------|-------|
| 1.1.1 | Create `Components/Pages/Metrics/MetricsDashboard.razor` | DONE | Created and build-validated on 2026-04-11 |
| 1.1.2 | Add `@page "/metrics"` directive | DONE | |
| 1.1.3 | Wire up Fluxor `Store.Metrics` state | DONE | Uses `MetricsState`, `LoadCurrentMetricsAction`, `LoadMetricSeriesAction` |
| 1.1.4 | Display time-series charts | DONE | Uses `TimeSeriesChart`, `ThroughputChart`, `LagAreaChart` |
| 1.1.5 | Show per-topic metrics and node metrics | DONE | Topic + node summaries now render on the page |
| 1.1.6 | Add auto-refresh timer | DONE | Refresh timer and freshness indicator added |
| 1.1.7 | Create `MetricsDashboard.razor.cs` code-behind | DONE | |

### 1.2 Fix `/messages` Page
| # | Task | Status | Notes |
|---|------|--------|-------|
| 1.2.1 | Add `@page "/messages"` to `MessageBrowser.razor` | DONE | Keep existing `@page "/messages/{TopicName}"` |
| 1.2.2 | Make `TopicName` parameter optional | DONE | `[SupplyParameterFromQuery]` |
| 1.2.3 | Add topic selector dropdown for when TopicName is null | DONE | |
| 1.2.4 | Load topic list from API on page init | DONE | |
| 1.2.5 | Navigate to `/messages/{topic}` on selection | DONE | |

### 1.3 Create `/security` Landing Page
| # | Task | Status | Notes |
|---|------|--------|-------|
| 1.3.1 | Create `Components/Pages/Security/SecurityOverviewPage.razor` | DONE | Created and build-validated on 2026-04-11 |
| 1.3.2 | Add `@page "/security"` directive | DONE | |
| 1.3.3 | Display summary cards for Users, API Keys, Audit, Auth | DONE | Each links to sub-page |
| 1.3.4 | Show quick stats (user count, API keys, audit entries) | DONE | Auth and audit summaries aligned to the real API contract |
| 1.3.5 | Create `SecurityOverviewPage.razor.cs` code-behind | DONE | |

### 1.4 Fix Topic Creation Dialog
| # | Task | Status | Notes |
|---|------|--------|-------|
| 1.4.1 | Inject `IDialogService` into `TopicList.razor.cs` | DONE | |
| 1.4.2 | Replace `OpenCreateDialog()` with `DialogService.Show<CreateTopicDialog>()` | DONE | |
| 1.4.3 | Update `CreateTopicDialog.razor.cs` to inject `IDialogService` | DONE | Uses `MudDialogInstance` cascade |
| 1.4.4 | Replace `OnClose.InvokeAsync()` with `MudDialog.Close()` | DONE | Uses `CascadingParameter MudDialogInstance` |
| 1.4.5 | Remove `_showCreateDialog` field from `TopicList.razor.cs` | DONE | |
| 1.4.6 | Remove `@if (_showCreateDialog)` block from `TopicList.razor` | DONE | |
| 1.4.7 | Handle dialog result to reload table on success | DONE | |

**Phase 1 Checklist:**
- [x] All nav links navigate to working pages
- [x] Create Topic button opens proper modal dialog
- [x] Messages page works with topic selector
- [x] Build succeeds without errors
- [ ] Manual test of all fixed pages

---

## Phase 2: File-Based Storage (Replace In-Memory Defaults)

**Status:** IN_PROGRESS | **Priority:** HIGH | **Estimate:** 24-40 hours

### 2.1 Core Storage Provider Changes
| # | Task | Status | Notes |
|---|------|--------|-------|
| 2.1.1 | Update `BeepStreamRuntimeFactory.cs` line 149 to default to `FileBasedStorageProvider` | DONE | Runtime factory now falls back to file storage |
| 2.1.2 | Add data directory configuration (env var or config file) | DONE | `BEEP_DATA_DIR` support added in default file-storage factory |
| 2.1.3 | Update `BeepStreaming.CreateSingleNode()` to use file storage by default | DONE | Generic single-node bootstrap now defaults to durable file-backed startup while honoring explicit `storage.provider=memory` |
| 2.1.4 | Ensure `CreateInMemory()` still works as explicit opt-in | DONE | `CreateInMemory()` now keeps the direct in-memory broker path unless storage-backed options are explicitly supplied |
| 2.1.5 | Add `BeepStreaming.CreateFromFile()` factory method | DONE | Added `CreateFromFile(string dataDirectory, BeepStreamingOptions? options = null)` with regression coverage |

### 2.2 File-Backed Store Implementations
**Note:** All 12 file-backed stores already exist in `Providers/File/`. The key change was making them the default (2.1).
| # | Task | Status | Notes |
|---|------|--------|-------|
| 2.2.1 | `FileCheckpointStore.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.2 | `FileEventStore.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.3 | `FileOffsetSeeker.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.4 | `FileIdempotencyStore.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.5 | `FileOutboxStore.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.6 | `FileDeadLetterWriter.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.7 | `FileSchemaRegistry.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.8 | `FileSagaStateStore.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.9 | `FileTenantStreamRegistry.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.10 | `FileSnapshotStore.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.11 | `FileDistributedLock.cs` | DONE | Already exists in `Providers/File/` |
| 2.2.12 | `FileLeaderElection.cs` | DONE | Already exists in `Providers/File/` |

### 2.3 Configuration System
| # | Task | Status | Notes |
|---|------|--------|-------|
| 2.3.1 | Add storage config section to `BeepStreamConfigFile` | DONE | JSON storage section now round-trips `provider`, `dataDirectory`, `segmentSizeBytes`, and `indexIntervalBytes` while preserving legacy nested provider blocks |
| 2.3.2 | Add `ResolveProviders()` support for file-based defaults | DONE | Config bootstrap now infers file storage from `storage.file.data.dir`, while explicit `storage.provider=memory` remains honored |
| 2.3.3 | Add environment variable support for data directory | DONE | `BEEP_DATA_DIR` in `CreateDefaultFileStorage()` |
| 2.3.4 | Add config validation for storage settings | DONE | File storage validation now checks inferred file configs, positive segment/index tuning, and index interval ordering |

### 2.4 Migration & Testing
| # | Task | Status | Notes |
|---|------|--------|-------|
| 2.4.1 | Add startup migration for in-memory to file export | DONE | `NodeRuntimeProfileFacade.SwitchStorageProviderAsync(..., Hot: true)` is now surfaced through the web Local Runtime flow, and built-in providers export committed offsets during migration by treating `ListConsumerGroupOffsetsAsync("")` as all consumer groups |
| 2.4.2 | Write unit tests for all file-backed stores | DONE | Targeted regression coverage exists for all 12 listed file-backed stores (`FileCheckpointStore`, `FileEventStore`, `FileOffsetSeeker`, `FileIdempotencyStore`, `FileOutboxStore`, `FileDeadLetterWriter`, `FileSchemaRegistry`, `FileSagaStateStore`, `FileTenantStreamRegistry`, `FileSnapshotStore`, `FileDistributedLock`, `FileLeaderElection`) and passed as a focused set on 2026-04-11 |
| 2.4.3 | Write integration tests for file storage end-to-end | DONE | `RuntimeProviderParityRegressionTest` now covers config bootstrap → start → ensure topic → publish → restart → consume against file storage |
| 2.4.4 | Benchmark file storage performance vs in-memory | DONE | Added `Beep.StreamingEvents.Benchmarks` with BenchmarkDotNet append/read/offset scenarios and captured the first short-run reports under `BenchmarkDotNet.Artifacts/results`; 1 KiB append, read, and offset commits are slower on file storage than in-memory, while latest-offset lookups stay in the same tens-of-nanoseconds range |
| 2.4.5 | Test data persistence across application restarts | DONE | Runtime-level restart regression proves topics and messages survive runtime recreation with the same data directory |

**Phase 2 Checklist:**
- [x] Default node creation uses file-based storage
- [x] Data persists across application restarts
- [x] All 12 stores have file-backed implementations
- [x] Configuration file support works
- [x] `CreateInMemory()` still works for testing
- [ ] All unit tests pass
- [ ] All integration tests pass

---

## Phase 3: Real-Time Data Accuracy (Overview Page)

**Status:** DONE | **Priority:** HIGH | **Estimate:** 16-24 hours

### 3.1 SignalR Push Integration
| # | Task | Status | Notes |
|---|------|--------|-------|
| 3.1.1 | Investigate SignalR-to-Fluxor data flow | DONE | Reviewed `StreamingHubService`, overview refresh, and cluster reducers |
| 3.1.2 | Ensure hub push events dispatch Fluxor actions | DONE | Added focused `StreamingHubServiceDispatchTest` coverage for metrics, node-status, and reconnect dispatch paths, and re-ran the typed metrics route tests as part of a 6-test focused validation pass |
| 3.1.3 | Fix `LoadClusterAction` to fire on page mount AND push events | DONE | Overview now reloads cluster summary on mount, manual refresh, timer refresh, and throttled metrics push updates |
| 3.1.4 | Fix `LoadCurrentMetricsAction` to fire on page mount AND push events | DONE | Overview still loads current metrics on mount/refresh, and live metrics pushes plus reconnects now trigger throttled `LoadCurrentMetricsAction` rehydration |
| 3.1.5 | Add error handling with retry logic for failed API calls | DONE | Cluster and metrics effects now add bounded store-level retries for transient failures after the typed HTTP client resilience pipeline, then surface the terminal error through failed actions |
| 3.1.6 | Ensure `RefreshNow()` triggers fresh API call | DONE | Overview refresh dispatches cluster + metrics reloads, and the periodic refresh now reuses the same full reload path |

### 3.2 Real-Time Indicators
| # | Task | Status | Notes |
|---|------|--------|-------|
| 3.2.1 | Add "Last updated" timestamp with color coding | DONE | Green < 5s, yellow < 30s, red > 30s |
| 3.2.2 | Add SignalR connection status indicator | DONE | |
| 3.2.3 | Add skeleton loaders for loading states | DONE | Overview now shows skeleton cards and topology placeholders during the initial summary load instead of empty metric values |
| 3.2.4 | Add auto-reconnect logic for SignalR disconnections | DONE | `StreamingHubService` now tracks live subscriptions, dispatches the initial connected state, and re-joins subscribed groups after reconnect |

### 3.3 API Layer Verification
| # | Task | Status | Notes |
|---|------|--------|-------|
| 3.3.1 | Verify `StreamingAdminHttpClient` endpoints return correct data | DONE | Added focused typed-client tests covering cluster summary, current metrics, and metric-series routes plus payload parsing in `Beep.StreamingEvents.Web.Tests` |
| 3.3.2 | Verify `StreamingAdminService` reads from file storage | DONE | Added focused admin metrics regression coverage showing `GetCurrentMetricsAsync` and `GetMetricSeriesAsync` project values from the runtime read model used by the provider-backed runtime |
| 3.3.3 | Ensure API service wired to same runtime as node | DONE | `Beep.StreamingEvents.Web.ApiService/Program.cs` creates one `streamRuntime` and registers the node, coordinator, runtime read model, storage provider, and `IStreamingAdminService` from that same runtime |

**Phase 3 Checklist:**
- [x] Overview page shows live, current data
- [x] SignalR push updates work correctly
- [x] Proper loading/error states
- [x] Auto-reconnect on SignalR disconnection
- [x] Data accuracy verified end-to-end

---

## Phase 4: Node & Cluster Management UX

**Status:** IN_PROGRESS | **Priority:** MEDIUM | **Estimate:** 24-32 hours

### Design Decision: Topics-First Architecture
- Topics are primary user-facing entity; nodes are infrastructure
- Users create topics → system auto-assigns partitions to nodes
- Admins manage nodes → see which topics/partitions they host
- Topology view bridges both perspectives

### 4.1 Node Creation Wizard
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.1 | Create guided "Add Node" wizard component | DONE | Added `NodeWizard` dialog with a 4-step `MudStepper`, shared config persistence, and wiring from Node List + Cluster Topology |
| 4.1.2 | Step 1: Choose node type (Broker, Controller, Gateway) | DONE | Wizard now guides ControllerBroker, Broker, and Observer creation with role-specific copy and cluster-shape context |
| 4.1.3 | Step 2: Configure storage (File, Azure Blob, AWS S3, Local) | DONE | Wizard now captures supported current backends (`memory`, `file`, `sqlite`, `litedb`, `postgres`, `sqlserver`, `redis`) and preserves storage config persistence |
| 4.1.4 | Step 3: Network settings (host, port, seeds) | DONE | Wizard now captures node id, cluster id, advertised URL, port, leader URL, seed nodes, and replication factor |
| 4.1.5 | Step 4: Review and create | DONE | Review step summarizes the node before create, then registers the node and persists the generated config |
| 4.1.6 | Validate node connectivity before adding | DONE | Wizard now runs review-step pre-flight checks, blocking create on local loopback port conflicts and unreachable/unhealthy seed `/health` endpoints while surfacing advertised-endpoint warnings |
| 4.1.7 | Show node creation progress with real-time status | DONE | Review step now shows a live register/persist/cluster-visibility/health timeline and keeps the dialog open until post-create validation finishes |

### 4.1.8 Wizard Validation — Step 1 (Node Type)
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.8.1 | Validate node type selection | DONE | Focused wizard validation now blocks missing or unsupported roles |
| 4.1.8.2 | Controller quorum check (odd number warning) | DONE | Wizard warns when adding a ControllerBroker would make the controller count even |
| 4.1.8.3 | Minimum broker check | DONE | Wizard warns when the resulting cluster shape would still have no broker-capable node |

### 4.1.9 Wizard Validation — Step 2 (Storage)
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.9.1 | Validate data directory path and write permission | DONE | File-backed storage now runs a temp-file write probe before allowing the wizard to advance past Storage |
| 4.1.9.2 | Check available disk space | DONE | File-backed storage now requires at least 1 GB of free space before create can continue |
| 4.1.9.3 | Validate Azure connection string | TODO | |
| 4.1.9.4 | Validate AWS credentials | TODO | Test ListBuckets |
| 4.1.9.5 | Shared path check for multi-node | TODO | |

### 4.1.10 Wizard Validation — Step 3 (Network)
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.10.1 | Validate hostname/IP format | DONE | Wizard pre-flight now resolves advertised and seed hosts before continuing |
| 4.1.10.2 | Check port availability | DONE | Wizard now checks local loopback port binding and probes remote advertised ports for existing TCP listeners |
| 4.1.10.3 | Validate seed node reachability | DONE | Wizard now validates seed DNS, TCP reachability, and `/health` responses before create |
| 4.1.10.4 | Seed node version compatibility check | DONE | Wizard now probes each reachable seed `/info` payload and warns when the reported node version differs from the local engine version |
| 4.1.10.5 | Replication factor vs node count validation | DONE | Wizard blocks replication factors above the post-add node count |
| 4.1.10.6 | Duplicate node ID check | DONE | Wizard blocks node IDs already present in the registered cluster view |

### 4.1.11 Wizard Validation — Step 4 (Pre-flight)
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.11.1 | Full connectivity test (Ping + TCP + HTTP) | DONE | Wizard pre-flight now includes ICMP ping alongside the existing seed TCP and `/health` probes; blocked ICMP degrades to a warning while TCP/HTTP remain authoritative |
| 4.1.11.2 | Cluster capacity check | TODO | |
| 4.1.11.3 | Storage compatibility check | DONE | Review pre-flight now compares the draft storage provider with the registered cluster storage baseline and warns on mixed-provider clusters |
| 4.1.11.4 | Network latency check | DONE | HTTP `/health` pre-flight timing now warns above 100 ms and fails seed checks above 500 ms |
| 4.1.11.5 | Clock sync check (NTP offset) | DONE | Wizard now reads seed `/info` cluster time and warns when adjusted drift exceeds 5 seconds |

### 4.1.12 Post-Creation Validation
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.12.1 | Verify node appears in cluster within 30s | DONE | Wizard now polls `/cluster/nodes` for up to 30 seconds and fails the workflow if the new node never becomes visible |
| 4.1.12.2 | Verify health endpoint responds | DONE | Wizard now probes the advertised `/health` endpoint after cluster visibility before allowing the workflow to complete |
| 4.1.12.3 | Test publish/consume on new node | DONE | Wizard now creates a temporary smoke-test topic, waits for a partition assigned to the new node, publishes to that partition, reads the message back via the admin message API, and cleans the topic up before closing the workflow |
| 4.1.12.4 | Verify storage accessible and writable | DONE | Wizard now re-runs storage validation after node creation and blocks completion on storage write or free-space failures |

### 4.1.8 Wizard Validation — Step 1 (Node Type)
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.8.1 | Validate node type selection | DONE | Focused wizard validation now blocks missing or unsupported roles |
| 4.1.8.2 | Controller quorum check (odd number warning) | DONE | Wizard warns when adding a ControllerBroker would make the controller count even |
| 4.1.8.3 | Minimum broker check | DONE | Wizard warns when the resulting cluster shape would still have no broker-capable node |

### 4.1.9 Wizard Validation — Step 2 (Storage)
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.9.1 | Validate data directory path and write permission | DONE | File-backed storage now runs a temp-file write probe before allowing the wizard to advance past Storage |
| 4.1.9.2 | Check available disk space | DONE | File-backed storage now requires at least 1 GB of free space before create can continue |
| 4.1.9.3 | Validate Azure connection string | TODO | |
| 4.1.9.4 | Validate AWS credentials | TODO | Test ListBuckets |
| 4.1.9.5 | Shared path check for multi-node | TODO | |

### 4.1.10 Wizard Validation — Step 3 (Network)
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.10.1 | Validate hostname/IP format | DONE | Wizard pre-flight now resolves advertised and seed hosts before continuing |
| 4.1.10.2 | Check port availability | DONE | Wizard now checks local loopback port binding and probes remote advertised ports for existing TCP listeners |
| 4.1.10.3 | Validate seed node reachability | DONE | Wizard now validates seed DNS, TCP reachability, and `/health` responses before create |
| 4.1.10.4 | Seed node version compatibility check | DONE | Wizard now probes each reachable seed `/info` payload and warns when the reported node version differs from the local engine version |
| 4.1.10.5 | Replication factor vs node count validation | DONE | Wizard blocks replication factors above the post-add node count |
| 4.1.10.6 | Duplicate node ID check | DONE | Wizard blocks node IDs already present in the registered cluster view |

### 4.1.11 Wizard Validation — Step 4 (Pre-flight)
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.11.1 | Full connectivity test (Ping + TCP + HTTP) | DONE | Wizard pre-flight now includes ICMP ping alongside the existing seed TCP and `/health` probes; blocked ICMP degrades to a warning while TCP/HTTP remain authoritative |
| 4.1.11.2 | Cluster capacity check | TODO | |
| 4.1.11.3 | Storage compatibility check | DONE | Review pre-flight now compares the draft storage provider with the registered cluster storage baseline and warns on mixed-provider clusters |
| 4.1.11.4 | Network latency check | DONE | HTTP `/health` pre-flight timing now warns above 100 ms and fails seed checks above 500 ms |
| 4.1.11.5 | Clock sync check (NTP offset) | DONE | Wizard now reads seed `/info` cluster time and warns when adjusted drift exceeds 5 seconds |

### 4.1.12 Post-Creation Validation
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.1.12.1 | Verify node appears in cluster within 30s | DONE | Wizard now polls `/cluster/nodes` for up to 30 seconds and fails the workflow if the new node never becomes visible |
| 4.1.12.2 | Verify health endpoint responds | DONE | Wizard now probes the advertised `/health` endpoint after cluster visibility before allowing the workflow to complete |
| 4.1.12.3 | Test publish/consume on new node | DONE | Wizard now creates a temporary smoke-test topic, waits for a partition assigned to the new node, publishes to that partition, reads the message back via the admin message API, and cleans the topic up before closing the workflow |
| 4.1.12.4 | Verify storage accessible and writable | DONE | Wizard now re-runs storage validation after node creation and blocks completion on storage write or free-space failures |

### 4.2 Cluster Topology View
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.2.1 | Create visual cluster topology diagram | DONE | Route: `/cluster/topology` |
| 4.2.2 | Show partition assignments per node | DONE | |
| 4.2.3 | Show leader/follower relationships | DONE | |
| 4.2.4 | Add cluster health summary with actionable alerts | DONE | Topology now surfaces live health alerts from cluster summary and under-replicated topic placement data |
| 4.2.5 | Add "Add Node" button on topology view | DONE | Register-node action is wired into the topology page |

### 4.3 Node Detail Page
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.3.1 | Create `Components/Pages/Cluster/NodeDetail.razor` | DONE | Route: `/cluster/nodes/{NodeId}` |
| 4.3.2 | Node configuration viewer/editor | DONE | Detail page now supports inline persisted config editing for storage provider, seeds, and replication factor |
| 4.3.3 | Storage usage and health display | DONE | Node detail now consumes cluster node-health snapshots for stored bytes, topic count, pending workload, runtime status, and health warnings alongside the persisted storage config |
| 4.3.4 | Partition assignments view | DONE | Hosted leader/replica partitions now load from topic detail metadata with ISR and health context |
| 4.3.5 | Metrics display (CPU, memory, disk, network) | DONE | Node detail now combines CPU and memory from node summary data with runtime message counters, traffic in/out, and disk free/capacity from enriched node-health snapshots; deeper disk-I/O and per-interface network probes remain future work |
| 4.3.6 | Log viewer | DONE | Node detail now exposes a filterable, paged node-scoped activity viewer via the security audit-log seam, and filtered audit counts now flow through the web client for accurate paging; dedicated runtime engine logs remain future work |
| 4.3.7 | Actions: restart, decommission, reassign partitions | DONE | Node detail now exposes restart, decommission, and a node-targeted partition reassignment action that triggers a cluster-wide rebalance through the live admin seam |

### 4.4 Cluster Configuration Page
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.4.1 | Create `Components/Pages/Cluster/ClusterConfig.razor` | DONE | Route exists at `/cluster/config`; the page now loads editable cluster settings through a dedicated projected cluster-config seam while leaving topic/storage/backup sections read-only |
| 4.4.2 | Cluster name, replication factor, min ISR settings | DONE | Cluster name, default replication factor, and min ISR now persist across the managed node configs in the active cluster scope; focused core and web regressions passed |
| 4.4.3 | Auto leader election settings | DONE | Automatic failover and unclean leader election toggles now save through the same cluster-config seam and survive refresh |
| 4.4.4 | Default topic configurations | DONE | Cluster config now persists partition/retention/cleanup/topic-RF defaults through managed node configs, and topic creation inherits them when callers omit overrides |
| 4.4.5 | Storage provider settings | IN_PROGRESS | Shared file-storage segment/index tuning now persists through cluster config; provider and per-node path/connection changes remain node-scoped |
| 4.4.6 | Backup/restore configuration | BLOCKED | Backup and restore are still request-driven storage operations with no canonical persisted cluster-config defaults to edit yet |

### 4.5 Expand Demo.Node Examples
| # | Task | Status | Notes |
|---|------|--------|-------|
| 4.5.1 | Extract shared utilities to `Demo.Node/Shared/` | DONE | `DemoNodeBase`, `DemoTopicCreator`, `DemoPayloads`, `DemoConsole`, and `DemoConfig` now back the demo examples |
| 4.5.2 | Refactor current Program.cs into `Examples/ThreeNodeCluster/` | DONE | Root `Program.cs` now launches `Examples/ThreeNodeCluster/ThreeNodeClusterDemo.cs` |
| 4.5.3 | Create SingleNode quick-start example | DONE | Added `Examples/SingleNode/SingleNodeQuickStartDemo.cs`, `config/single-node.json`, and launcher selection via `BEEP_demoExample` or CLI arg |
| 4.5.4 | Create Schema Registry example | DONE | Added `SchemaRegistryDemo` plus `config/schema-registry.json`; validated schema registration, compatibility evolution, JSON payload validation, and schema-tagged publish/consume. Avro/Protobuf payload validation remains unsupported in this runtime path. |
| 4.5.5 | Create DLQ + Retry example | DONE | Added `Examples/DlqRetry/DlqRetryDemo.cs` plus `config/dlq-retry.json`; validated poison-message retries, file-backed dead-lettering, dry-run inspection, replay to the original topic, and successful post-remediation consumption. File DLQ replay now republishes through the live runtime broker with a fresh replay event ID so the active consumer actually sees the replay. |
| 4.5.6 | Create Saga Pattern example | DONE | Added `Examples/SagaPattern/SagaPatternDemo.cs` plus `config/saga-pattern.json`; validated one successful order and one shipping-failure order with reverse-order compensation. Making this runtime-honest required aligning saga version transitions in `SagaOrchestrator` and normalizing optimistic-concurrency handling in both `InMemorySagaStateStore` and `FileSagaStateStore`. |
| 4.5.7 | Create Outbox Pattern example | DONE | Added `Examples/OutboxPattern/OutboxPatternDemo.cs` plus `config/outbox-pattern.json`; validated a SQLite transaction that commits the business order row and outbox row before starting the dispatcher, then confirmed the dispatcher drained the pending outbox row into the topic and marked it `Dispatched`. |
| 4.5.8 | Create Connectors example | DONE | Added `Examples/Connectors/ConnectorsDemo.cs` plus `config/connectors.json`; validated the built-in file-system source and sink connectors by moving two JSON files from inbox -> topic -> JSONL export with zero degraded connectors. |
| 4.5.9 | Create Geo-Replication example | DONE | Added `Examples/GeoReplication/GeoReplicationDemo.cs` plus `config/geo-replication.json`; validated publish on `cluster-a`, replication into `cluster-b`, target-side consumption of both events, and monitor snapshot `replicated=2/errors=0`. |
| 4.5.10 | Create Functions example | DONE | Added `Examples/Functions/FunctionsDemo.cs` plus `config/functions.json`; validated three custom `FunctionManager` deployments (filter, map, aggregate), producing 2 high-value outputs, 3 enriched outputs, and final aggregate counts `customer-1=2` / `customer-2=1`. |
| 4.5.11 | Add sample config files for all examples | DONE | `Demo.Node/config/` now includes the single-node, schema-registry, DLQ, saga, outbox, connectors, geo-replication, functions, and the three cluster leader/follower example profiles (11 JSON files total). |
| 4.5.12 | Add Docker Compose files | DONE | Added `docker/docker-compose.single.yml`, `docker/docker-compose.cluster.yml`, and `docker/docker-compose.full.yml`; validated all three with `docker compose config`. |
| 4.5.13 | Add README.md with run instructions | DONE | Added `Beep.StreamingEvents.Demo.Node/README.md` with local run commands, config inventory, and Docker usage notes. |

**Phase 4 Checklist:**
- [x] Guided node creation wizard works with full validation
- [x] Visual cluster topology view displays correctly
- [x] Node detail pages with full management
- [x] Cluster configuration page works
- [x] Real-time node status updates via SignalR
- [x] 9+ Demo.Node examples covering all major patterns
- [x] Shared demo utilities and sample configs
- [x] Docker Compose files for easy cluster spin-up

---

## Phase 5: UX Polish & User Friendliness

**Status:** IN_PROGRESS | **Priority:** MEDIUM | **Estimate:** 32-48 hours

### 5.1 Navigation Restructuring
| # | Task | Status | Notes |
|---|------|--------|-------|
| 5.1.1 | Update `NavMenu.razor` with new navigation structure | DONE | DASHBOARD, STREAMS, RELIABILITY, MONITORING, PLATFORM, ADMIN |
| 5.1.2 | Update `NavConstants.cs` with new route constants | DONE | Canonical routes now namespace dashboard, streams, reliability, monitoring, platform, and admin pages |
| 5.1.3 | Add redirects for old routes to new routes | DONE | `LegacyRouteMap` + `LegacyRouteRedirect.razor` preserve old bookmarks and deep links |
| 5.1.4 | Test all navigation links | DONE | `dotnet build` for `Web.Web` succeeded; filtered `LegacyRouteMapTest` run passed 27/27 |

### 5.2 Page-Specific Improvements
| # | Task | Status | Notes |
|---|------|--------|-------|
| 5.2.1 | Topics: Add visual partition distribution chart | DONE | Added `PartitionDistributionChart` to topic detail and surfaced busiest-partition summary chips on 2026-04-11. |
| 5.2.2 | Topics: Show topic creation success with link to detail | DONE | Topic creation now returns the created topic name and shows a snackbar with a deep-link action back to the new detail page. |
| 5.2.3 | Topics: Add bulk delete with confirmation | DONE | Topic list now supports current-page multi-select, excludes internal topics, and confirms destructive bulk deletes before issuing admin API calls. |
| 5.2.4 | Topics: Add topic config editor in detail view | DONE | Inline topic config editing was already present; this slice retained it and added success/error snackbar feedback after saves. |
| 5.2.5 | Messages: Add message viewer with JSON formatting | DONE | `MessageValueFormatter` now emits syntax-highlighted JSON markup and preserves raw display for binary/base64 payloads. |
| 5.2.6 | Messages: Add message filtering by key, headers, time | DONE | Message filters now flow end to end through the browser, Fluxor store, typed client, API route, and admin service with paged results. |
| 5.2.7 | Messages: Add live tail with auto-scroll | DONE | `MessageBrowser` now supports append-based tail polling plus JS-backed auto-scroll to the newest message anchor. |
| 5.2.8 | Messages: Add message producer with template support | DONE | Producer panel now offers JSON, text, and binary templates with encoding-aware validation and submission. |
| 5.2.9 | Consumer Groups: Add lag visualization per partition | DONE | Consumer group detail and list views already render lag bars, and the detail summary includes a lag chart for quick partition scans. |
| 5.2.10 | Consumer Groups: Add group state timeline | DONE | Consumer group detail now shows a session-observed state timeline with state chips, timestamps, member counts, and lag context. |
| 5.2.11 | Consumer Groups: Add offset reset with preview | DONE | `ResetOffsetDialog` previews requested/effective offsets plus replay/skip totals before submit; focused `ConsumerGroupPageHelpersTest` validation passed 2/2. |
| 5.2.12 | Dashboard: Add customizable dashboard widgets | DONE | Overview now supports widget hide/show, drag/drop plus arrow-button reordering, and local-storage persistence for the chosen layout. |
| 5.2.13 | Dashboard: Add time range selector (5m, 1h, 24h, 7d) | DONE | Overview history now switches between 5m/1h/24h/7d via the typed admin history client; focused `OverviewPageHelpersTest` validation passed 6/6 after the dashboard helper additions. |
| 5.2.14 | Dashboard: Add export dashboard as image/PDF | DONE | Overview now captures the live dashboard as an SVG download and opens the same snapshot in a print-ready PDF flow from the page header. |
| 5.2.15 | Dashboard: Add alert threshold configuration inline | DONE | Overview now surfaces core alert thresholds inline, loads current rules, and supports quick-create plus mute/unmute actions without leaving the dashboard. |

### 5.3 General UX Improvements
| # | Task | Status | Notes |
|---|------|--------|-------|
| 5.3.1 | Replace empty states with skeleton loaders on all pages | TODO | |
| 5.3.2 | Add consistent error banners with retry actions | TODO | |
| 5.3.3 | Add confirmation dialogs for destructive operations | TODO | Delete, purge, decommission |
| 5.3.4 | Add toast notifications for successful operations | TODO | Use MudBlazor Snackbar |
| 5.3.5 | Add search & filter to all list pages | TODO | |
| 5.3.6 | Consistent pagination across all tables | TODO | |
| 5.3.7 | Responsive design for tablets | TODO | |
| 5.3.8 | Dark mode works on all pages | TODO | |
| 5.3.9 | Add keyboard shortcuts for common actions | TODO | Refresh, search, create |
| 5.3.10 | Add CSV/JSON export for tables and metrics | TODO | |

### 5.4 Onboarding & Help
| # | Task | Status | Notes |
|---|------|--------|-------|
| 5.4.1 | Improve setup wizard (`WizardStep1-4.razor`) | TODO | |
| 5.4.2 | Add context-sensitive help tooltips | TODO | |
| 5.4.3 | Add "get started" content on empty pages | TODO | |
| 5.4.4 | Add documentation links from each section | TODO | |
| 5.4.5 | Add demo mode to populate demo data | TODO | |

**Phase 5 Checklist:**
- [x] Navigation restructured and tested
- [ ] All page-specific improvements implemented
- [ ] General UX improvements applied across all pages
- [ ] Onboarding help and documentation added
- [ ] Manual UX review on multiple screen sizes

---

## Phase 6: Production Hardening

**Status:** TODO | **Priority:** LOW | **Estimate:** 24-40 hours

### 6.1 Backup & Restore
| # | Task | Status | Notes |
|---|------|--------|-------|
| 6.1.1 | Ensure backup/restore works with file-based storage | TODO | |
| 6.1.2 | Add scheduled backup configuration | TODO | |
| 6.1.3 | Add backup verification | TODO | |
| 6.1.4 | Add point-in-time restore | TODO | |

### 6.2 Monitoring & Alerting
| # | Task | Status | Notes |
|---|------|--------|-------|
| 6.2.1 | Add system health checks (disk, memory, connections) | TODO | |
| 6.2.2 | Add configurable alert thresholds | TODO | |
| 6.2.3 | Add alert notification channels (webhook, email) | TODO | |
| 6.2.4 | Add alert history and acknowledgment | TODO | |

### 6.3 Performance
| # | Task | Status | Notes |
|---|------|--------|-------|
| 6.3.1 | Add connection pooling for HTTP clients | TODO | |
| 6.3.2 | Add response caching for frequently-read data | TODO | |
| 6.3.3 | Optimize large table rendering (virtualization) | TODO | |
| 6.3.4 | Add performance metrics endpoint | TODO | |

### 6.4 Security
| # | Task | Status | Notes |
|---|------|--------|-------|
| 6.4.1 | Ensure all API endpoints require authentication | TODO | |
| 6.4.2 | Add role-based access control enforcement | TODO | |
| 6.4.3 | Add audit logging for all admin operations | TODO | |
| 6.4.4 | Add API key rotation workflow | TODO | |

**Phase 6 Checklist:**
- [ ] Production-ready backup/restore
- [ ] Comprehensive monitoring and alerting
- [ ] Performance optimizations applied
- [ ] Security hardening complete
- [ ] Load testing completed
- [ ] Production deployment tested

---

## Progress Summary

| Phase | Total Tasks | Completed | In Progress | Blocked | Remaining | Progress |
|-------|-------------|-----------|-------------|---------|-----------|----------|
| Phase 1: Fix Broken Pages | 24 | 24 | 0 | 0 | 0 | 100% |
| Phase 2: File-Based Storage | 24 | 23 | 0 | 0 | 1 | 96% |
| Phase 3: Real-Time Data | 13 | 12 | 1 | 0 | 0 | 92% |
| Phase 4: Node Management | 54 | 11 | 1 | 0 | 42 | 20% |
| Phase 5: UX Polish | 32 | 0 | 0 | 0 | 32 | 0% |
| Phase 6: Production Hardening | 16 | 0 | 0 | 0 | 16 | 0% |
| **TOTAL** | **163** | **70** | **2** | **0** | **91** | **43%** |

---

## Blockers & Notes

| Date | Phase | Blocker/Note | Resolution |
|------|-------|-------------|------------|
| 2026-04-11 | Phase 1 | Web project build now succeeds after Messages, Metrics, Security, and cluster-page fixes. | Manual browser validation of the new/updated pages is still pending. |
| 2026-04-12 | Phase 5 | Full web-suite parity tests can still fail for unrelated `PersistenceBackendParityRegressionTest` cases because `admin.db` may be locked during execution. | Messages validation now relies on focused route/formatter/admin regression runs until the shared DB lock flake is addressed separately. |

---

## Completed Items Log

| Date | Phase | Item | Notes |
|------|-------|------|-------|
| 2026-04-11 | Phase 1 | Messages, Metrics, Security pages and topic dialog | Build-validated in `Beep.StreamingEvents.Web.Web.csproj`; manual UI pass still pending. |
| 2026-04-12 | Phase 5 | Messages UX slice | Added JSON highlighting, richer filters, live tail with auto-scroll, and template-driven produce flows; focused web and core message regression tests both passed 2/2. |
| 2026-04-11 | Phase 2 | Storage JSON section and validation | `BeepStreamConfigFile` now round-trips file storage tuning fields in the JSON `storage` section and validates inferred/explicit file configs. |
| 2026-04-11 | Phase 2 | Runtime-level file persistence and restart regression | Focused tests now cover config bootstrap, publish, restart, and persisted replay through the restarted runtime. |
| 2026-04-11 | Phase 3 | Overview live-refresh and reconnect slice | Overview now uses skeleton placeholders during first load, reloads cluster summary on the shared refresh path and throttled metrics pushes, and SignalR subscriptions persist across reconnect with group rejoin; web project build revalidated. |
| 2026-04-11 | Phase 3 | Overview fetch retry and runtime wiring slice | Cluster and metrics effects now use bounded transient retries plus reconnect-triggered rehydration, `LoadCurrentMetricsAction` fires from live push paths, and ApiService wiring to the shared `streamRuntime` was code-verified; web project build revalidated. |
| 2026-04-11 | Phase 3 | Metrics route and runtime verification tests | Added focused web-client route tests for cluster/metrics endpoints and core admin metrics projection tests against the runtime read model; both targeted test runs passed. |
| 2026-04-11 | Phase 4 | Cluster topology and node detail scaffolds | Pages compile and routes exist; deeper management workflows remain in progress. |
| 2026-04-11 | Phase 4 | Data-driven topology alerts and hosted partition views | Cluster topology now uses topic detail placement data for leader/replica alerts, and node detail shows hosted partitions with ISR/health context; web project build revalidated. |
| 2026-04-11 | Phase 4 | Node detail persisted config editing | Node detail now supports inline editing for managed storage and cluster-seed settings using the existing admin save-config contract; web project build revalidated. |
| 2026-04-11 | Phase 4 | Node detail runtime/storage health snapshot | Cluster API and typed client now expose `GetNodeHealthAsync()`, and node detail uses that existing watchdog-backed snapshot for stored bytes, pending workload, message totals, consumer-group activity, and runtime status; focused route coverage plus web/API project builds passed. |
| 2026-04-11 | Phase 4 | Node detail recent audit activity | Security audit filtering now supports `resource`, write operations capture preferred route values like `nodeId` plus request details, and node detail shows recent activity for the selected node; focused audit tests plus web/API project builds passed. |
| 2026-04-11 | Phase 4 | Node detail partition reassignment action | The live admin seam now exposes node-targeted partition reassignment by triggering the existing cluster rebalance path, Node detail surfaces that action explicitly, and focused route/lifecycle tests plus a full solution build passed. |
| 2026-04-11 | Phase 4 | Node detail runtime disk and traffic metrics | Runtime counters now flow through publish/consume execution into watchdog-backed node-health snapshots, node detail renders traffic in/out plus disk free/capacity alongside CPU and memory, and focused core plus web route tests passed. |
| 2026-04-11 | Phase 4 | Node detail activity viewer filtering and paging | The audit count endpoint/client now accept filters, the in-memory audit store now matches persistent backend filter semantics for principal/action/resource/result, and Node detail exposes a filterable paged node activity viewer; focused web regressions passed. |
| 2026-04-11 | Phase 4 | Cluster configuration editor | `/cluster/config` now supports editing cluster name, default replication factor, min ISR, automatic failover, and unclean leader election through a projected cluster-config GET/PUT seam over persisted node configs; focused core and web regressions passed, while topic/storage/backup defaults remain read-only. |
| 2026-04-11 | Phase 4 | DLQ retry demo and file replay runtime fix | Added the runnable `DlqRetryDemo` plus `config/dlq-retry.json`, then fixed `FileDlqReprocessor` so file-backed replay actually republishes with a fresh replay identity through the live runtime broker; focused DLQ regressions passed and `dotnet run --no-launch-profile -- dlq-retry` completed successfully. |
| 2026-04-11 | Phase 4 | Saga pattern demo and saga-store versioning fixes | Added the runnable `SagaPatternDemo` plus `config/saga-pattern.json`, validated forward progress and reverse-order compensation via focused saga regressions and `dotnet run --no-launch-profile -- saga`, and fixed stale version-handling seams in `SagaOrchestrator`, `InMemorySagaStateStore`, and `FileSagaStateStore` so persisted saga transitions behave consistently. |
| 2026-04-11 | Phase 4 | Outbox pattern demo | Added the runnable `OutboxPatternDemo` plus `config/outbox-pattern.json`, validated a SQLite business transaction that commits both the order row and pending outbox row before broker publish, then enabled the existing dispatcher and confirmed the pending record was published and marked `Dispatched` via `dotnet run --no-launch-profile -- outbox`. |
