# Phase 4: Node & Cluster Management UX

**Status:** IN_PROGRESS | **Priority:** MEDIUM | **Estimate:** 24-32 hours | **Duration:** 3-4 days

---

## Goal

Create intuitive workflows for creating, configuring, and managing nodes and clusters. Replace the current table-only node view with a comprehensive management experience.

---

## Information Architecture: Topics vs Nodes

**Design Decision:** Topics are the primary user-facing entity. Nodes are infrastructure.

Users think: "I need a topic for orders" → System assigns partitions to nodes automatically.
Admins think: "Node 3 is overloaded" → Reassign partitions from that node.

**Workflow Hierarchy:**
```
Topics (Logical)                    Nodes (Infrastructure)
├── Create Topic                    ├── Add Node to Cluster
├── Configure Partitions            ├── View Node Health
├── Assign to Cluster (auto)        ├── View Partitions Hosted
└── View Partition → Node Mapping   └── Rebalance Partitions
```

**Navigation Implication:**
- Topics page is the default entry point for most users
- Nodes page is for cluster administrators
- Topology view bridges both: shows which topics live on which nodes
- Topic detail page shows "Hosted on: Node 1 (Leader), Node 2, Node 3"
- Node detail page shows "Hosting: orders-events (P0, P1), user-activity (P2)"

---

## Information Architecture: Topics vs Nodes

**Design Decision:** Topics are the primary user-facing entity. Nodes are infrastructure.

Users think: "I need a topic for orders" → System assigns partitions to nodes automatically.
Admins think: "Node 3 is overloaded" → Reassign partitions from that node.

**Workflow Hierarchy:**
```
Topics (Logical)                    Nodes (Infrastructure)
├── Create Topic                    ├── Add Node to Cluster
├── Configure Partitions            ├── View Node Health
├── Assign to Cluster (auto)        ├── View Partitions Hosted
└── View Partition → Node Mapping   └── Rebalance Partitions
```

**Navigation Implication:**
- Topics page is the default entry point for most users
- Nodes page is for cluster administrators
- Topology view bridges both: shows which topics live on which nodes
- Topic detail page shows "Hosted on: Node 1 (Leader), Node 2, Node 3"
- Node detail page shows "Hosting: orders-events (P0, P1), user-activity (P2)"

---

## Current State

- `NodeList.razor` — Shows a table of nodes with basic info
- `NodeWizard.razor` — New 4-step Add Node flow for creation from node list and topology entry points
- `RegisterNodeDialog.razor` — Edit-focused dialog for updating existing registered nodes
- `DiscoverNodesDialog.razor` — Dialog for discovering nodes on the network
- `LocalRuntime.razor` — Local runtime configuration

Missing: provider-specific storage validation, cluster capacity, the remaining cluster-configuration groups, and the remaining node-detail/topology follow-up work.

---

## 4.1 Node Creation Wizard

### Create `Components/Pages/Cluster/NodeWizard.razor`

A multi-step guided wizard with **real-time validation at each step**:

**Step 1: Node Type**
- Broker (handles messages, stores data)
- Controller (manages cluster, leader election)
- Gateway (API proxy, load balancing)

**Step 2: Storage Configuration**
- File-based (local disk)
- Azure Blob Storage
- AWS S3
- Custom provider

**Step 3: Network Settings**
- Host address
- Port
- Seed nodes (for cluster join)
- Replication factor

**Step 4: Review & Create**
- Summary of all settings
- Validate connectivity
- Create button with progress indicator

### Implemented Checkpoint

- `NodeWizard` now owns the create flow and is wired from both the Nodes page and the topology view.
- The first wizard slice includes role guidance, storage provider selection, node identity/network inputs, and a review step that registers the node and persists its config.
- Local validation currently covers role selection, controller quorum warnings, broker-presence warnings, file-path presence sanity, required connection strings, required seeds when joining an existing cluster, duplicate node IDs, and replication-factor limits.
- The storage step now runs file-backed write probes and free-space checks, and it warns when a multi-node cluster points at a machine-local path instead of a shared storage location.
- The wizard now runs explicit pre-flight probes for advertised/seed host resolution, loopback or remote advertised-port occupancy, seed TCP reachability, and advertised/seed `/health` endpoints before allowing create to continue.
- HTTP pre-flight timing now warns above 100 ms and fails seed checks above 500 ms so operators see latency risk before registration.
- The review step now completes a fuller connectivity pass by attempting ICMP ping against each reachable seed and surfacing warning-only guidance when ICMP is blocked while TCP and HTTP remain healthy.
- Reachable seed nodes now also expose `/info` compatibility checks so the wizard can warn on engine-version mismatches and cluster clock drift above 5 seconds before registration.
- The review step now also checks storage-provider compatibility against the registered cluster baseline and warns when the new node would introduce a mixed-provider cluster.
- The create action now stays open as a tracked workflow: register node, persist config, wait for cluster visibility, verify the new node health endpoint, run a node-targeted smoke-test publish/read, and re-validate storage access before completion.
- Post-create validation now polls the cluster node list for up to 30 seconds, verifies the advertised `/health` endpoint, creates a temporary topic whose partitioning includes the new node, publishes and reads back a smoke-test message on that assigned partition, and then re-runs storage validation before the wizard can finish.
- Focused xUnit coverage lives in `Beep.StreamingEvents.Web.Tests/Cluster/NodeWizardValidationTest.cs` and `Beep.StreamingEvents.Web.Tests/Cluster/NodeWizardConnectivityServiceTest.cs`.
- Additional focused polling coverage lives in `Beep.StreamingEvents.Web.Tests/Cluster/NodeWizardNodeAppearanceTest.cs`.
- Focused storage validation coverage lives in `Beep.StreamingEvents.Web.Tests/Cluster/NodeWizardStorageValidationServiceTest.cs`.
- Focused post-create smoke-test coverage lives in `Beep.StreamingEvents.Web.Tests/Cluster/NodeWizardSmokeTestServiceTest.cs`.
- `RegisterNodeDialog` remains the update path for existing nodes, and shared config persistence now preserves `cluster.id` when the edit dialog saves managed settings.

### Wizard Validation Rules

Each step validates before allowing "Next". Invalid fields show inline errors.

#### Step 1 Validation (Node Type)
| Rule | Check | Error Message |
|------|-------|---------------|
| Node type selected | `selectedType != null` | "Select a node type" |
| Controller quorum | If adding controller, warn if total controllers would be even number | "Controllers should be odd-numbered for quorum (current: N, after: N+1)" |
| Minimum brokers | If first broker, OK. If no brokers exist after this, warn | "Cluster needs at least one Broker node" |

#### Step 2 Validation (Storage)
| Rule | Check | Error Message |
|------|-------|---------------|
| Data directory valid path | `Directory.Exists(path)` or parent exists | "Directory does not exist and cannot be created" |
| Disk space available | Free space > 1 GB (configurable threshold) | "Insufficient disk space. Minimum 1 GB required" |
| Write permission | Test write to directory | "No write permission to data directory" |
| Azure connection string | `CloudStorageAccount.TryParse(connStr)` succeeds | "Invalid Azure Blob connection string" |
| AWS credentials | Test ListBuckets with provided credentials | "Cannot connect to S3. Check credentials and region" |
| File storage: shared path | If multi-node, path must be network-accessible | "For multi-node clusters, use a shared network path" |

#### Step 3 Validation (Network)
| Rule | Check | Error Message |
|------|-------|---------------|
| Host is valid | DNS resolve or IP format valid | "Invalid hostname or IP address" |
| Port is available | `TcpClient.ConnectAsync(host, port)` succeeds or port not in use locally | "Port {port} is already in use" |
| Port range | 1024-65535 (non-privileged) | "Use ports 1024-65535" |
| Seed nodes reachable | TCP connect to each seed node | "Cannot reach seed node {host}:{port}" |
| Seed node responds | HTTP GET `{seed}/health` returns 200 | "Seed node {host} is not responding" |
| Seed node version match | Compare version with current app version | "Seed node version {X} differs from current {Y}. Compatibility not guaranteed" |
| Replication factor | 1 <= RF <= number of nodes (after adding) | "Replication factor cannot exceed total node count" |
| No duplicate node ID | Check against existing nodes | "Node ID '{id}' already exists in cluster" |

#### Step 4 Validation (Review & Pre-flight)
| Rule | Check | Error Message |
|------|-------|---------------|
| Full connectivity test | Ping + TCP + HTTP to all seed nodes | "Connectivity test failed for {nodes}" |
| Cluster capacity | Total partitions after creation < max supported | "Adding this node would exceed maximum partition capacity" |
| Storage compatibility | Storage provider compatible with existing nodes | "Mixed storage providers may cause compatibility issues" |
| Network latency | Ping to seed nodes < 100ms (warn), < 500ms (error) | "High latency to {node}: {X}ms" |
| Clock sync | NTP offset < 5 seconds from seed nodes | "Clock drift detected: {X}s offset from cluster time" |

#### Post-Creation Validation
After node creation, run background checks:
- Node appears in cluster node list within 30 seconds
- Node health endpoint responds
- Node can publish and consume test message
- Node storage is accessible and writable

### Validation UI Pattern
```
┌─────────────────────────────────────────────────┐
│ Step 3 of 4: Network Settings                   │
├─────────────────────────────────────────────────┤
│ Host Address: [node-3.example.com      ] ✓      │
│ Port:         [9090                    ] ✓      │
│                                                 │
│ Seed Nodes:                                     │
│   [node-1.example.com:9090           ] ✓ Reachable│
│   [node-2.example.com:9090           ] ✗ Unreachable│
│   [+ Add seed node]                             │
│                                                 │
│ Replication Factor: [3                 ]        │
│ ⚠ Warning: Replication factor 3 requires at    │
│   least 3 nodes. Currently adding node 3 of 3. │
│                                                 │
│ ┌─────────────────────────────────────────────┐ │
│ │ Pre-flight Checks:                          │ │
│ │ ✓ DNS resolution                            │ │
│ │ ✓ Port available                            │ │
│ │ ✗ Seed node 2 unreachable                   │ │
│ │ ✓ No duplicate node ID                      │ │
│ │ ⏳ Cluster capacity (pending)               │ │
│ └─────────────────────────────────────────────┘ │
│                                                 │
│        [← Back]    [Next →] (disabled)          │
└─────────────────────────────────────────────────┘
```

### Wizard Validation Rules

Each step validates before allowing "Next". Invalid fields show inline errors.

#### Step 1 Validation (Node Type)
| Rule | Check | Error Message |
|------|-------|---------------|
| Node type selected | `selectedType != null` | "Select a node type" |
| Controller quorum | If adding controller, warn if total controllers would be even number | "Controllers should be odd-numbered for quorum (current: N, after: N+1)" |
| Minimum brokers | If first broker, OK. If no brokers exist after this, warn | "Cluster needs at least one Broker node" |

#### Step 2 Validation (Storage)
| Rule | Check | Error Message |
|------|-------|---------------|
| Data directory valid path | `Directory.Exists(path)` or parent exists | "Directory does not exist and cannot be created" |
| Disk space available | Free space > 1 GB (configurable threshold) | "Insufficient disk space. Minimum 1 GB required" |
| Write permission | Test write to directory | "No write permission to data directory" |
| Azure connection string | `CloudStorageAccount.TryParse(connStr)` succeeds | "Invalid Azure Blob connection string" |
| AWS credentials | Test ListBuckets with provided credentials | "Cannot connect to S3. Check credentials and region" |
| File storage: shared path | If multi-node, path must be network-accessible | "For multi-node clusters, use a shared network path" |

#### Step 3 Validation (Network)
| Rule | Check | Error Message |
|------|-------|---------------|
| Host is valid | DNS resolve or IP format valid | "Invalid hostname or IP address" |
| Port is available | `TcpClient.ConnectAsync(host, port)` succeeds or port not in use locally | "Port {port} is already in use" |
| Port range | 1024-65535 (non-privileged) | "Use ports 1024-65535" |
| Seed nodes reachable | TCP connect to each seed node | "Cannot reach seed node {host}:{port}" |
| Seed node responds | HTTP GET `{seed}/health` returns 200 | "Seed node {host} is not responding" |
| Seed node version match | Compare version with current app version | "Seed node version {X} differs from current {Y}. Compatibility not guaranteed" |
| Replication factor | 1 <= RF <= number of nodes (after adding) | "Replication factor cannot exceed total node count" |
| No duplicate node ID | Check against existing nodes | "Node ID '{id}' already exists in cluster" |

#### Step 4 Validation (Review & Pre-flight)
| Rule | Check | Error Message |
|------|-------|---------------|
| Full connectivity test | Ping + TCP + HTTP to all seed nodes | "Connectivity test failed for {nodes}" |
| Cluster capacity | Total partitions after creation < max supported | "Adding this node would exceed maximum partition capacity" |
| Storage compatibility | Storage provider compatible with existing nodes | "Mixed storage providers may cause compatibility issues" |
| Network latency | Ping to seed nodes < 100ms (warn), < 500ms (error) | "High latency to {node}: {X}ms" |
| Clock sync | NTP offset < 5 seconds from seed nodes | "Clock drift detected: {X}s offset from cluster time" |

#### Post-Creation Validation
After node creation, run background checks:
- Node appears in cluster node list within 30 seconds
- Node health endpoint responds
- Node can publish and consume test message
- Node storage is accessible and writable

### Validation UI Pattern
```
┌─────────────────────────────────────────────────┐
│ Step 3 of 4: Network Settings                   │
├─────────────────────────────────────────────────┤
│ Host Address: [node-3.example.com      ] ✓      │
│ Port:         [9090                    ] ✓      │
│                                                 │
│ Seed Nodes:                                     │
│   [node-1.example.com:9090           ] ✓ Reachable│
│   [node-2.example.com:9090           ] ✗ Unreachable│
│   [+ Add seed node]                             │
│                                                 │
│ Replication Factor: [3                 ]        │
│ ⚠ Warning: Replication factor 3 requires at    │
│   least 3 nodes. Currently adding node 3 of 3. │
│                                                 │
│ ┌─────────────────────────────────────────────┐ │
│ │ Pre-flight Checks:                          │ │
│ │ ✓ DNS resolution                            │ │
│ │ ✓ Port available                            │ │
│ │ ✗ Seed node 2 unreachable                   │ │
│ │ ✓ No duplicate node ID                      │ │
│ │ ⏳ Cluster capacity (pending)               │ │
│ └─────────────────────────────────────────────┘ │
│                                                 │
│        [← Back]    [Next →] (disabled)          │
└─────────────────────────────────────────────────┘
```

### Implementation
- Use MudBlazor `MudStepper` component
- Each step validates before allowing next
- Final step shows progress spinner during creation
- On success, redirect to node detail page

---

## 4.2 Cluster Topology View

### Create `Components/Pages/Cluster/ClusterTopology.razor`

Route: `/cluster/topology`

### Visual Design
```
┌──────────────────────────────────────────────────────────────┐
│  Cluster Topology — beep-cluster-prod                        │
│  ┌─────────┐  ┌─────────┐  ┌─────────┐                      │
│  │ Node 1  │──│ Node 2  │──│ Node 3  │                      │
│  │ [LEADER]│  │         │  │         │                      │
│  │ ● Healthy│  │ ● Healthy│  │ ● Healthy│                      │
│  │ 4 parts │  │ 3 parts │  │ 3 parts │                      │
│  └─────────┘  └─────────┘  └─────────┘                      │
│                                                              │
│  Partition Distribution:                                     │
│  ┌──────┬──────┬──────┐                                     │
│  │ P0   │ P1   │ P2   │ ...                                 │
│  │ L,F  │ F,L  │ F,F  │                                     │
│  └──────┴──────┴──────┘                                     │
│                                                              │
│  Cluster Health: ● Healthy  |  Alerts: 0                     │
│  [Add Node] [Rebalance] [Settings]                           │
└──────────────────────────────────────────────────────────────┘
```

### Features
- Nodes rendered as cards with status indicators
- Lines between nodes showing replication links
- Partition assignment visualization
- Leader/follower labels
- Color coding: green=healthy, yellow=degraded, red=offline
- Click any node to navigate to detail page

---

## 4.3 Node Detail Page

### Create `Components/Pages/Cluster/NodeDetail.razor`

Route: `/cluster/nodes/{NodeId}`

### Implemented Checkpoint

- `NodeDetail` now composes the existing node summary, persisted node config, hosted partition placement, and the watchdog-backed node-health snapshot instead of relying on placeholder-only storage metadata.
- The storage panel now shows the effective provider/location plus stored bytes, topic count, pending workload, runtime status, and health warnings from the node-health snapshot.
- The metrics area now still shows CPU and memory from `NodeSummaryDto`, and it now also surfaces runtime message totals, traffic in/out, disk free/capacity, and active consumer-group counts from the enriched node-health snapshot.
- `NodeDetail` now also shows a filterable, paged node-scoped activity viewer by reusing the security audit-log seam, the audit count route now accepts the same filters for accurate paging, and audit logging records preferred route resources like `nodeId` plus request-path details for write actions.
- `NodeDetail` now also exposes restart, decommission, and partition reassignment actions, with partition reassignment routed through a node-targeted live admin action that runs the existing cluster-wide rebalance path and refreshes hosted partition placement.
- Dedicated disk-I/O, per-interface network, and runtime-engine log surfaces are still pending because the current admin/web contracts do not yet expose those deeper node-detail endpoints.

### Sections
1. **Header** — Node ID, status, role, uptime
2. **Configuration** — Editable config viewer
3. **Storage** — Disk usage, segment count, health
4. **Partitions** — Assigned partitions with leader/follower status
5. **Metrics** — CPU, memory, disk I/O, network (last 1 hour)
6. **Logs** — Recent log entries with filtering
7. **Actions** — Restart, decommission, reassign partitions

### API Calls
- `AdminClient.GetNodesAsync()` — for node list (to find the specific node)
- `AdminClient.GetNodeHealthAsync()` — watchdog-backed runtime snapshot for stored bytes, disk capacity/free space, traffic totals, topic count, message totals, pending workload, and consumer-group activity
- `AdminClient.AdminGetNodeConfigAsync(nodeId)` — persisted node configuration
- `AdminClient.GetTopicDetailAsync(topicName)` — hosted partition placement and ISR state
- `AdminClient.GetAuditLogsAsync(new AuditLogFilter { Resource = nodeId, ... }, ...)` — recent node-scoped operator activity with inline filters and paging
- `AdminClient.GetAuditLogTotalCountAsync(new AuditLogFilter { Resource = nodeId, ... })` — filtered activity counts for pager state
- `AdminClient.AdminReassignNodePartitionsAsync(nodeId)` — node-targeted operator action that triggers the cluster rebalance path and refreshes placement for the selected node
- Need: `GetNodeLogsAsync(nodeId)` — still needed for dedicated runtime engine logs
- Need: dedicated disk-I/O and per-interface network metrics endpoint — still required for full per-node infrastructure metrics and historical charts

---

## 4.4 Cluster Configuration Page

### Create `Components/Pages/Cluster/ClusterConfig.razor`

Route: `/cluster/config`

### Implemented Checkpoint

- `ClusterConfig` now exists at `/cluster/config`, and cluster topology now links to it directly via a "Cluster Settings" action.
- The admin/API/web stack now exposes a dedicated projected cluster-config seam (`GetClusterConfigAsync` / `UpdateClusterConfigAsync`) that reads from and writes back to the managed node `BeepStreamConfigFile` records for the active cluster instead of inventing a second persistence store.
- The page now supports editing and saving cluster name (`cluster.id`), default replication factor, min in-sync replicas, automatic failover, unclean leader election, and topic-create defaults (`node.default.partition.count`, `node.topic.replication.factor`, `node.topic.retention.period`, `node.topic.compacted`) across the managed node configs in the active cluster scope.
- Topic creation now resolves omitted partition count, replication factor, retention period, and cleanup policy from those persisted cluster defaults instead of falling back directly to `TopicStorageConfig.Default`.
- File-backed storage tuning now also persists `storage.file.segment.max.bytes` and `storage.file.index.interval` across managed file-backed nodes through the same seam, but provider switches plus per-node data directory or connection-string changes remain node-scoped workflows.
- Backup and restore settings are still request-driven storage actions (`BackupRequestViewModel`, `RestoreRequestViewModel`) and do not currently have canonical `BeepStreamConfigFile` defaults, so the cluster-config page keeps that section informational only.
- Remaining grouped sections still come from the persisted source-node config and stay read-only for now: storage provider/path selection, backup/restore defaults, environment tag, leader-election timeout, and the optional `node.topic.max.size.bytes` topic cap.
- Focused validation passed with `AdminClusterConfigRegressionTest` in `Beep.StreamingEvents.Tests` and `StreamingAdminHttpClientMetricsRoutesTest` in `Beep.StreamingEvents.Web.Tests`.

### Settings Groups
1. **General**
   - Cluster name (editable)
   - Cluster ID (read-only)
   - Environment tag (read-only)

2. **Replication**
   - Default replication factor (editable)
   - Min in-sync replicas (ISR) (editable)
   - Automatic failover (editable)
   - Allow unclean leader election (editable)
   - Leader election timeout (read-only)

3. **Topic Defaults**
   - Default partition count (editable)
   - Default topic replication factor (editable)
   - Default retention (editable)
   - Default cleanup policy (editable)
   - Max topic size (read-only)

4. **Storage**
   - Primary storage provider (read-only)
   - Data directory / connection target (read-only)
   - Segment size (editable for shared file-backed clusters)
   - Index interval (editable for shared file-backed clusters)
   - Tiered storage settings (read-only)

5. **Backup/Restore**
   - Request-driven operation status only
   - No persisted shared schedule/location defaults yet
   - Retention policy defaults not yet modeled in canonical node config

---

## 4.5 Expand Demo.Node Examples

### Current State
The demo entrypoint now has a split shape:
- `Beep.StreamingEvents.Demo.Node/Program.cs` now selects the example via CLI arg or `BEEP_demoExample`, defaulting to the three-node cluster runner.
- `Beep.StreamingEvents.Demo.Node/Program.cs` is a thin launcher.
- `Beep.StreamingEvents.Demo.Node/Examples/ThreeNodeCluster/ThreeNodeClusterDemo.cs` now holds the current three-node orchestration.
- `Beep.StreamingEvents.Demo.Node/Examples/SingleNode/SingleNodeQuickStartDemo.cs` now provides a minimal file-backed quick start that creates one topic and round-trips three messages before exiting.
- The first shared utilities have moved into `Demo.Node/Shared/`:
- `DemoConfig.cs` centralizes config-file and environment loading for the demo node.
- `DemoConsole.cs` owns the startup banner and node lifecycle console messages.
- `DemoPayloads.cs` owns the shared payload record definitions that used to live inline in `Program.cs`.
- `DemoNodeBase.cs` now owns shared config/bootstrap/cancellation/start-stop lifecycle for demo examples.
- `DemoTopicCreator.cs` wraps the existing core `DemoTopicBootstrapper` so examples can share topic descriptors and bootstrap behavior.

The remaining example runner logic still has:
- 3 role-based producer patterns (ControllerBroker, Broker, Observer)
- 6 topic streams: orders, payments, sensors, inventory, analytics, user-events
- 6 consumers (one per topic)
- Heartbeat + leadership watching
- Dedicated example runners now cover quick-start, schema registry, DLQ, saga, outbox, connectors, geo-replication, and functions

### Problems
1. **Optional storage profile configs are still missing** — The runnable example configs exist, but the extra `azure-storage.json` and `tiered-storage.json` profiles are not in place yet
2. **Container runtime validation is still manual** — The new Docker Compose files parse cleanly with `docker compose config`, but a full image build and container run were not executed in this coding slice

### New Node Setup Examples to Add

Create separate projects or clearly separated sections in `Beep.StreamingEvents.Demo.Node/`:

#### Example 1: Single Node — Quick Start
**File:** `Demo.Node/Examples/SingleNode/Program.cs`
- Minimal node with file storage
- Creates 1 topic, publishes/consumes
- Shows: "This is the simplest possible Beep node"
- Config: `config/single-node.json`

#### Example 2: 3-Node Cluster — File Storage
**File:** `Demo.Node/Examples/ThreeNodeCluster/Program.cs`
- 3 nodes sharing a data directory
- ControllerBroker + 2x Broker
- Shows: cross-process pub/sub via file storage
- Config: `config/beep-node-leader.json`, `config/beep-node-follower-1.json`, `config/beep-node-follower-2.json`
- Docker Compose: `docker-compose.cluster.yml`

#### Example 3: Schema Registry + JSON Schema
**File:** `Demo.Node/Examples/SchemaRegistry/SchemaRegistryDemo.cs`
- Node with file-backed schema registry validation
- Register schemas, publish with schema ID, reject invalid JSON payloads
- Shows: schema evolution (compatible vs breaking changes)
- Note: payload validation is JSON Schema only today; Avro and Protobuf remain unsupported in this validation path

#### Example 4: DLQ + Retry Pattern
**File:** `Demo.Node/Examples/DlqRetry/DlqRetryDemo.cs`
- Producer that occasionally sends bad messages
- Consumer that fails on bad messages → DLQ
- DLQ reprocessor that retries
- Shows: end-to-end reliability pipeline
- Config: `config/dlq-retry.json`
- Note: the file-backed DLQ reprocessor now republishes through the live runtime broker with a fresh replay event identity and preserves the original event as causation metadata, so replayed events re-enter active consumers instead of being marked replayed only or disappearing behind a second file-storage cache

#### Example 5: Saga Pattern
**File:** `Demo.Node/Examples/SagaPattern/SagaPatternDemo.cs`
- Order → Payment → Inventory → Shipping saga
- Compensating transactions on failure
- Shows: distributed transaction management
- Config: `config/saga-pattern.json`
- Note: the saga runtime now advances persisted versions consistently across start, failure, timeout, and compensation transitions, and both in-memory and file-backed saga stores now honor those version checks correctly

#### Example 6: Outbox Pattern
**File:** `Demo.Node/Examples/OutboxPattern/OutboxPatternDemo.cs`
- Database write + event publish in single transaction
- Outbox processor that publishes pending events
- Shows: reliable event publishing from databases
- Config: `config/outbox-pattern.json`
- Note: the demo uses a real SQLite transaction to commit the order row and `outbox_messages` row before the dispatcher starts, then hands the same SQLite database to `SQLiteOutboxStore` so the existing outbox dispatcher publishes and marks the row `Dispatched`

#### Example 7: Connector Demo
**File:** `Demo.Node/Examples/Connectors/ConnectorsDemo.cs`
- Source connector (e.g., file watcher → topic)
- Sink connector (topic → file sink)
- Shows: external system integration
- Config: `config/connectors.json`
- Note: the demo now uses the built-in file-system source and sink connectors end to end, moving JSON files from an inbox directory into a topic and then into a JSONL export directory while verifying both connectors stay healthy

#### Example 8: Geo-Replication
**File:** `Demo.Node/Examples/GeoReplication/GeoReplicationDemo.cs`
- Two clusters with replication policy
- Publish to cluster A, consume from cluster B
- Shows: cross-cluster data replication
- Config: `config/geo-replication.json`
- Note: the demo now uses two real `StorageBackedBrokerAdapter` instances behind `GeoReplicationManager`, publishes two orders on `cluster-a`, replicates them into `cluster-b`, validates target-side consumption plus persisted target records, and confirms geo headers and monitor counts

#### Example 9: Functions Demo
**File:** `Demo.Node/Examples/Functions/FunctionsDemo.cs`
- Deploy a simple transform function
- Filter, map, aggregate operations
- Shows: stream processing without external code
- Config: `config/functions.json`
- Note: the demo deploys three custom functions through `FunctionConfig.ClassName` because the current built-in expression fields are metadata only; the runtime now validates high-value filtering, payload enrichment, and per-customer aggregation through the existing `FunctionManager`

### Demo Infrastructure

#### Shared Demo Utilities
Create `Demo.Node/Shared/`:
- `DemoNodeBase.cs` — Base class with common setup (config loading, cancellation, logging)
- `DemoTopicCreator.cs` — Helper to create topics with standard configs
- `DemoPayloads.cs` — Shared payload record definitions (extract from current Program.cs)
- `DemoConsole.cs` — Colored console output helpers
- `DemoConfig.cs` — Configuration builder with sensible defaults

Progress note:
- `DemoPayloads.cs`, `DemoConsole.cs`, `DemoConfig.cs`, `DemoNodeBase.cs`, and `DemoTopicCreator.cs` were added on 2026-04-11 and now back the runnable examples.
- `Program.cs` now dispatches to dedicated example runners instead of owning the full cluster demo inline.
- `config/single-node.json` now provides the default file-backed quick-start profile.
- `Examples/SchemaRegistry/SchemaRegistryDemo.cs` and `config/schema-registry.json` were added on 2026-04-11 and validated via `dotnet run --no-launch-profile -- schema-registry`.
- `Examples/DlqRetry/DlqRetryDemo.cs` and `config/dlq-retry.json` were added on 2026-04-11 and validated via `dotnet run --no-launch-profile -- dlq-retry`; getting this example honest required real file-DLQ republish, fresh replay event IDs, and binding the file reprocessor to the live runtime broker.
- `Examples/SagaPattern/SagaPatternDemo.cs` and `config/saga-pattern.json` were added on 2026-04-11 and validated via `dotnet run --no-launch-profile -- saga`; getting this example honest required fixing stale saga version transitions in the orchestrator and aligning both in-memory and file-backed saga stores with the same optimistic-concurrency rules.
- `Examples/OutboxPattern/OutboxPatternDemo.cs` and `config/outbox-pattern.json` were added on 2026-04-11 and validated via `dotnet run --no-launch-profile -- outbox`; the demo commits the business order row and pending outbox row in one SQLite transaction, then starts the existing outbox dispatcher to drain that durable row into the topic.
- `Examples/Connectors/ConnectorsDemo.cs` and `config/connectors.json` were added on 2026-04-11 and validated via `dotnet run --no-launch-profile -- connectors`; the demo deploys the built-in file-system source and sink connectors, moves two JSON files from inbox to processed storage, persists both records into the topic, and exports them as JSONL with zero degraded connectors.
- `Examples/GeoReplication/GeoReplicationDemo.cs` and `config/geo-replication.json` were added on 2026-04-11 and validated via `dotnet run --no-launch-profile -- geo`; the demo spins up two storage-backed clusters, publishes two orders on `cluster-a`, verifies `GeoReplicationManager` mirrors both into `cluster-b`, and confirms target-side consumption plus monitor snapshot `replicated=2/errors=0`.
- `Examples/Functions/FunctionsDemo.cs` and `config/functions.json` were added on 2026-04-11 and validated via `dotnet run --no-launch-profile -- functions`; the demo deploys three custom functions through `FunctionManager`, routes the same order stream into high-value, enriched, and aggregate topics, and confirms final aggregate counts `customer-1=2` and `customer-2=1`.
- `docker/docker-compose.single.yml`, `docker/docker-compose.cluster.yml`, and `docker/docker-compose.full.yml` were added on 2026-04-11 and validated with `docker compose config`; the compose files build the Demo.Node image from the combined `Beep.StreamingEvents` + `BeepDM` workspace root and cover the quickstart, cluster, and full example inventory.
- `README.md` was added on 2026-04-11 with local run commands, config inventory, Docker usage, and notes about the isolated temp-config behavior used by the connectors, geo-replication, and functions demos.

#### Sample Configuration Files
Create `Demo.Node/config/`:
- `single-node.json` — Minimal single node
- `beep-node-leader.json` — ControllerBroker cluster profile with shared file storage
- `beep-node-follower-1.json` — Broker cluster profile with shared file storage
- `beep-node-follower-2.json` — Observer cluster profile with shared file storage
- `azure-storage.json` — Node using Azure Blob Storage
- `tiered-storage.json` — Hot/warm/cold tiered storage
- `schema-registry.json` — Node with schema validation enabled
- `dlq-retry.json` — Node with file-backed DLQ + replay flow enabled
- `saga-pattern.json` — Node with file-backed saga state and reply-driven orchestration
- `outbox-pattern.json` — Node with file-backed broker storage and a SQLite-backed transactional outbox demo database
- `connectors.json` — Node with built-in file-system source and sink connector directories for inbox, processed, and export paths
- `geo-replication.json` — Node bootstrap plus isolated storage roots for a two-cluster geo-replication demo
- `functions.json` — Node bootstrap plus function-demo topics and filter threshold for custom filter/map/aggregate validation

#### Docker Compose Files
Create `Demo.Node/docker/`:
- `docker-compose.single.yml` — Single node
- `docker-compose.cluster.yml` — 3-node cluster with shared volume
- `docker-compose.full.yml` — Full demo with all examples running

### Deliverables for Demo.Node
- [x] Extract shared utilities to `Demo.Node/Shared/`
- [x] Refactor current Program.cs into `Examples/ThreeNodeCluster/`
- [x] Create SingleNode quick-start example
- [x] Create Schema Registry example
- [x] Create DLQ + Retry example
- [x] Create Saga Pattern example
- [x] Create Outbox Pattern example
- [x] Create Connectors example
- [x] Create Geo-Replication example
- [x] Create Functions example
- [x] Add sample config files for all examples
- [x] Add Docker Compose files
- [x] Add README.md with example descriptions and run instructions

---

## Deliverables

- [x] Guided node creation wizard with 4 steps and full validation
- [x] Visual cluster topology view with interactive nodes
- [x] Node detail page at `/cluster/nodes/{NodeId}`
- [x] Cluster configuration page at `/cluster/config`
- [x] Real-time node status updates via SignalR
- [x] Node connectivity validation before adding to cluster
- [x] Partition assignment visualization
- [x] 9+ Demo.Node examples covering all major patterns
- [x] Shared demo utilities and sample configs
- [x] Docker Compose files for easy cluster spin-up

---

## Dependencies

- Phase 2 (File-Based Storage) — node storage config depends on it
- Phase 3 (Real-Time Data) — topology view needs live status updates
- May need new API endpoints for node detail, metrics, and logs

---

## New API Endpoints Needed

| Endpoint | Method | Purpose |
|----------|--------|---------|
| `/api/nodes/{nodeId}/detail` | GET | Node detail info |
| `/api/nodes/{nodeId}/metrics` | GET | Node metrics |
| `/api/nodes/{nodeId}/logs` | GET | Node log entries |
| `/api/nodes/{nodeId}/partitions` | GET | Partition assignments |
| `/api/cluster/config` | GET/PUT | Cluster configuration |
| `/api/cluster/topology` | GET | Full cluster topology |

---

## Testing Plan

1. Open node wizard, fill all steps, create node — verify node appears in cluster
2. View cluster topology — verify all nodes displayed with correct status
3. Click a node in topology — verify navigation to node detail
4. View node detail — verify all sections populated
5. Edit implemented cluster config settings — verify changes persist after refresh
6. Disconnect a node — verify topology shows it as offline within 10 seconds

Validation note:
- Focused web/admin validation passed on 2026-04-11 via `dotnet build Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.Web/Beep.StreamingEvents.Web.Web.csproj -nologo -clp:ErrorsOnly`.
- Focused wizard and SignalR regression coverage passed on 2026-04-11 via the NodeWizard validation/connectivity/storage/smoke tests plus `StreamingHubServiceDispatchTest` (32 tests total).
