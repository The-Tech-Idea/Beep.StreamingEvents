# Beep Streaming Platform — Configuration Reference

## Overview

Beep Streaming currently exposes two configuration dialects plus one authoring layer:

- host-facing inputs such as `beep-node.json`, `BEEP_*` environment variables, and CLI overrides consumed by `IConfiguration`
- shared engine configuration carried as `BeepStreamConfigFile` and Kafka-style `.properties` keys
- authoring utilities under `Config/` that create, import, validate, or preview host-facing configuration

The shared runtime does not read `Config/` types directly at startup. Hosts first build `IConfiguration`, `BeepStreamHostConfiguration.Create(...)` normalizes host keys into engine keys, and the runtime then consumes the resulting `BeepStreamConfigFile`.

For the operational guide that explains local-runtime ownership, source precedence, starter profiles, and troubleshooting, see [RuntimeConfigurationGuide.md](RuntimeConfigurationGuide.md).

```properties
# This is a comment
cluster.id=my-cluster
replication.factor=3
```

Configuration files can be loaded via the `BeepStreamConfigFile` class or passed directly to the `BeepStreaming` factory. Host applications can also start from JSON, environment variables, or CLI values and normalize them through `BeepStreamHostConfiguration`.

---

## Configuration Surfaces And Responsibility Matrix

| Layer | Primary types and files | Input shape | Defaults owner | Validation behavior | Main consumers |
|---|---|---|---|---|---|
| Authoring seed | `Config/WizardPresets.cs`, `Config/WizardState.cs`, `Console/Wizard/WizardRunner.cs` | interactive prompts or preset data | `WizardState` property defaults plus preset values | prompt-level guidance only | `InitCommand`, `NodeConfigWriter`, `DockerComposeWriter` |
| Topology import | `Config/TopologyFileReader.cs` | YAML or JSON topology mapped into `WizardState` | `TopologyFileReader.ToState(...)` fills topic, cluster, and HTTP fallbacks | file-not-found, unsupported extension, and parse errors fail fast | `InitCommand --from` |
| Pre-write connection check | `Config/ConnectionTester.cs` | provider name plus connection string | none | resolves a provider and probes `ListTopicsAsync`; returns a success or failure result instead of crashing callers | `WizardRunner`, bootstrap tooling |
| Host config cascade | `Beep.StreamingEvents.Console/PlatformHost.cs`, `Beep.StreamingEvents.Demo.Node/Program.cs`, `NodeConfigSetCommand`, `StorageSwitchCommand` | `beep-node.json`, `BEEP_*`, CLI args | host-specific fallbacks such as generated node id and file search order | no unified schema pass; relies on `IConfiguration` plus downstream normalization | console host, demo node, authoring commands |
| Host normalization | `BeepStreamHostConfiguration.cs` | key lookup delegate mapped into engine keys | `storage.provider` defaults to `memory`; aliases are accepted for node, storage, and tier keys | null accessor guard only; missing values are deferred to later defaults | `PlatformHost`, web and demo hosts, runtime bootstrap |
| Shared engine config | `BeepStreamConfigFile.cs` | `.properties` text or an in-memory property map | typed getters and `To*` projection methods provide defaults | malformed `key=value` lines throw `FormatException`; missing keys usually fall back | `BeepStreaming.CreateFromConfig`, `BeepStreamRuntimeFactory`, cluster bootstrap, storage utilities |
| Runtime options and provider resolution | `BeepStreamingOptions.cs`, `BeepStreaming.ResolveProviders(...)`, `BeepStreamRuntimeFactory.cs` | provider names plus optional concrete services | `NormalizeProviderName()` falls back to `memory`; runtime factory injects in-memory implementations and tier defaults | unknown providers throw `ArgumentException`; planned-but-missing providers throw `NotSupportedException` | shared runtime bootstrap, hot migration helpers, connection testing |
| Advisory admin validation | `ConfigValidator` in `Config/PlaygroundMode.cs`, `Admin/StreamingAdminService.Observability.cs` | JSON-serialized `BeepStreamingOptions` | built-in rule set plus custom `IConfigRule` additions | returns diagnostics and warnings; does not gate startup | admin API, examples, tooling |

### Host Source Precedence

`PlatformHost` uses a host-facing cascade where later sources win:

1. `./beep-node.json`
2. `~/.beep/beep-node.json`
3. `/etc/beep/beep-node.json`
4. `BEEP_*` environment variables
5. command-line arguments

`Beep.StreamingEvents.Demo.Node` uses a simpler variant:

1. `BEEP_configFile` or `beep-node.json`
2. `BEEP_*` environment variables

### Boundary Rule

`Config/` owns authoring utilities, topology import, connection checks, compose generation, playground helpers, and advisory validation. Shared runtime bootstrap remains owned by `BeepStreamHostConfiguration`, `BeepStreamConfigFile`, `BeepStreamingOptions`, and `BeepStreamRuntimeFactory`.

### Admin-Persisted Node Files

For operational node management, the canonical source of truth is `NodeSpec` persisted by `NodeAdminManager` into `beep-node-{nodeId}.json`. Startup then consumes whatever is stored in that node JSON file. Node startup does not maintain a second admin-only schema in memory.

Node JSON is for node identity, role, storage, HTTP, and cluster wiring. Topic lifecycle is intentionally separate: create, update, and delete topics through the admin topic APIs or the Topics page instead of embedding topic definitions into node config.

### Construction Inventory

These are the source-of-truth construction paths for runtime config in the current codebase.

| Path | Entry points | Notes |
|---|---|---|
| Host bootstrap from `IConfiguration` | `BeepStreamHostConfiguration.Create(...)`, `BeepStreamHostConfiguration.CreateEffective(...)` | Console and web startup normalize host-facing JSON, env vars, and CLI values into `BeepStreamConfigFile`. |
| Direct node-file load | `BeepStreamConfigFile.LoadJson(...)`, `LoadJsonAsync(...)`, `LoadJsonWithDiagnostics(...)` | Used for canonical node JSON persistence and migration-aware reads. |
| Runtime-profile authoring | `NodeRuntimeProfileConfigMapper.BuildConfig(...)` | Guided and advanced Local Runtime flows produce canonical `BeepStreamConfigFile` output from typed profile definitions. |
| Registered-node persistence rehydration | `BeepStreamConfigFile.FromNodeConfigRecord(...)` and `.ToNodeConfigRecord(...)` | JSON and SQLite node repositories round-trip remote-node config through the same canonical core model. |
| Engine/bootstrap projection | `BeepStreamRuntimeFactory.Create(BeepStreamConfigFile, ...)` and `BeepStreaming.ResolveProviders(...)` | Canonical config is projected into runtime/provider options here. |

### Write Path Inventory

These are the source-of-truth persisted node-config writers.

| Surface | Main write path | Persistence target |
|---|---|---|
| Console guided init | `InitCommand` → `WizardRunner` → `NodeConfigWriter` | User-level node config path by default, canonical JSON via `BeepStreamConfigFile.SaveJsonAsync(...)` |
| Console direct edits | `node config set`, `storage switch` via `NodeRuntimeProfileFacade` | Same canonical node config path, with precedence-aware warnings |
| Web Local Runtime | `NodeRuntimeProfileFacade` through `/api/v1/node-config` | Local ApiService runtime node file |
| Web registered nodes, JSON mode | `NodeAdminManager` → `JsonFileNodeRepository.SaveNodeConfigAsync(...)` | `beep-node-{nodeId}.json` under configured node-config directory |
| Web registered nodes, SQLite mode | `NodeAdminManager` → `SqliteNodeRepository` → `IAdminDbContext.SaveNodeConfigAsync(...)` | `node_configs` table in admin SQLite database |

### Round-Trip Fidelity

| Surface | Fidelity status | Notes |
|---|---|---|
| Local runtime node config | Full canonical round-trip | Structured JSON fields plus `properties` bag preserve extension keys through `BeepStreamConfigFile`. |
| Registered-node persistence | Full structured-node round-trip plus `Extra` bag | Core mapping preserves structured node fields and extension/provider keys; older reduced file-provider rows now repair `StorageConnectionString` into canonical `storage.file.data.dir`. |
| Admin setup persistence | Separate by design | Admin setup/auth persistence is intentionally not part of the streaming runtime config contract. |

### Canonical Write Contract

The canonical persisted node-runtime contract is:

1. Authoritative in-memory representation: `BeepStreamConfigFile`
2. Preferred persisted node-file format: host-facing JSON emitted by `ToJson()` / `SaveJsonAsync(...)`
3. Compatibility inputs: legacy alias keys and reduced older persisted forms that are normalized on load
4. Version marker: top-level `configVersion` in canonical JSON
5. Extension preservation: any keys outside the structured host-facing JSON sections are preserved losslessly under the `properties` bag

---

## Table of Contents

- [Configuration Surfaces And Responsibility Matrix](#configuration-surfaces-and-responsibility-matrix)
1. [Quick Start](#1-quick-start)
2. [Configuration File Format](#2-configuration-file-format)
3. [Node Configuration](#3-node-configuration)
4. [Cluster Configuration](#4-cluster-configuration)
5. [Replication Configuration](#5-replication-configuration)
6. [Topic Configuration](#6-topic-configuration)
7. [Consumer Configuration](#7-consumer-configuration)
8. [Retry Policy Configuration](#8-retry-policy-configuration)
9. [Duration Format](#9-duration-format)
10. [Storage Provider Configuration](#10-storage-provider-configuration)
11. [Enums Reference](#11-enums-reference)
12. [Loading Configuration in Code](#12-loading-configuration-in-code)
13. [Merging Multiple Config Files](#13-merging-multiple-config-files)
14. [Exporting Configuration](#14-exporting-configuration)
15. [Factory Methods](#15-factory-methods)
16. [Architecture Overview](#16-architecture-overview)

---

## 1. Quick Start

### Single Node (Development)

```csharp
// One line — in-memory, no config file needed
var node = BeepStreaming.CreateInMemory();
```

### Single Node from Config File

Create `node.properties`:
```properties
node.id=dev-node-1
node.role=ControllerBroker
node.default.partition.count=4
node.channel.capacity=10000
```

Load and run:
```csharp
var node = BeepStreaming.CreateFromConfig("node.properties");
```

### Cluster from Config File

Create `cluster.properties`:
```properties
cluster.id=prod-cluster
cluster.min.nodes=3
cluster.auto.failover=true

replication.factor=3
replication.min.insync.replicas=2
replication.acks=All

cluster.nodes.0.id=controller-1
cluster.nodes.0.role=ControllerBroker
cluster.nodes.1.id=broker-1
cluster.nodes.1.role=Broker
cluster.nodes.2.id=broker-2
cluster.nodes.2.role=Broker
```

Load and run:
```csharp
var cluster = BeepStreaming.CreateClusterFromConfig("cluster.properties");
await cluster.StartAsync();
```

---

## 2. Configuration File Format

### Syntax

| Element | Rule |
|---------|------|
| Key-value pair | `key=value` |
| Comment line | Starts with `#` or `!` |
| Blank line | Ignored |
| Key naming | Dot-separated, hierarchical (e.g. `cluster.health.check.interval`) |
| Case sensitivity | Keys are **case-insensitive** |
| Whitespace | Trimmed from both key and value |

### Example

```properties
# Beep Streaming — Production Cluster Configuration
# Environment: production
# Last updated: 2026-03-23

# ── Cluster Identity ──
cluster.id=prod-orders-cluster

# ── Replication ──
replication.factor=3
replication.min.insync.replicas=2
replication.acks=All

# ── Nodes ──
cluster.nodes.0.id=ctrl-1
cluster.nodes.0.role=ControllerBroker
cluster.nodes.1.id=broker-1
cluster.nodes.1.role=Broker
```

---

## 3. Node Configuration

Node settings control a single streaming node's behavior.

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `node.id` | string | auto-generated | Unique node identifier |
| `node.role` | enum | `Broker` | Role in cluster: `Controller`, `Broker`, `Observer`, `ControllerBroker` |
| `node.default.partition.count` | int | `4` | Default number of partitions for new topics |
| `node.channel.capacity` | int | `10000` | Bounded channel capacity per partition (backpressure threshold) |
| `node.shutdown.drain.timeout` | duration | `15s` | Time to wait for inflight messages during graceful shutdown |
| `node.retention.sweep.interval` | duration | `5m` | Interval between automatic retention cleanup sweeps |

### Role Guidance

| Role | Recommended use |
|-----|------|
| `ControllerBroker` | Single control-plane leader that owns topology, partition planning, and leader-facing admin flows. It can also host partitions. |
| `Broker` | Normal data-plane node for partition hosting, produce/consume traffic, and scale-out capacity. |
| `Observer` | Passive or monitoring-oriented node for read-only, follower, or analytics workloads. Do not treat it as the primary write target. |

### Operational Notes

- Admin-created node registrations persist to `beep-node-{nodeId}.json` and are read back at startup.
- Nodes are allowed to start healthy with zero topics assigned; they remain idle until topics are created through admin or clients.
- Topic creation is not part of node JSON authoring.

### Default Topic Settings (applied when topics are created without overrides)

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `node.topic.retention.period` | duration | `7d` | Maximum age of messages before retention kicks in |
| `node.topic.max.size.bytes` | long | unlimited | Maximum total topic size in bytes before retention |
| `node.topic.compacted` | bool | `false` | Log compaction — only keep latest value per key |
| `node.topic.replication.factor` | int | `1` | Per-topic replication factor |

### Example: `node.properties`

```properties
# Single-node development configuration
node.id=dev-node-001
node.role=ControllerBroker
node.default.partition.count=4
node.channel.capacity=50000
node.shutdown.drain.timeout=30s
node.retention.sweep.interval=10m

# Topic defaults
node.topic.retention.period=7d
node.topic.max.size.bytes=1073741824
node.topic.compacted=false
node.topic.replication.factor=1
```

---

## 4. Cluster Configuration

Cluster settings control the multi-node cluster behavior.

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `cluster.id` | string | auto-generated | Unique cluster identifier |
| `cluster.replication.factor` | int | `1` | Cluster-level replication factor |
| `cluster.min.nodes` | int | `1` | Minimum nodes required for the cluster to operate |
| `cluster.auto.failover` | bool | `true` | Automatically reassign partitions when a node dies |
| `cluster.assignment.strategy` | enum | `RoundRobin` | Partition assignment strategy: `Range`, `RoundRobin`, `Sticky`, `CooperativeSticky` |

### Health & Watchdog

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `cluster.health.check.interval` | duration | `10s` | How often the watchdog probes node health |
| `cluster.suspect.threshold` | duration | `10s` | No heartbeat for this long → node becomes Suspect |
| `cluster.node.dead.threshold` | duration | `30s` | No heartbeat for this long while Suspect → node declared Dead |

### Consumer Group Coordination

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `cluster.session.timeout` | duration | `30s` | Consumer is considered dead if no heartbeat within this period |
| `cluster.consumer.heartbeat.interval` | duration | `3s` | Background heartbeat check interval |
| `cluster.rebalance.timeout` | duration | `60s` | Maximum time to wait for all members to join during a rebalance |
| `cluster.cooperative.rebalance` | bool | `false` | Use cooperative (incremental) rebalance instead of eager |

### Node List (indexed)

Define initial cluster nodes using indexed keys:

| Key Pattern | Type | Description |
|-------------|------|-------------|
| `cluster.nodes.{N}.id` | string | Node ID for the Nth node (0-based) |
| `cluster.nodes.{N}.role` | enum | Role for the Nth node |
| `cluster.nodes.{N}.default.partition.count` | int | Partition count override for this node |
| `cluster.nodes.{N}.channel.capacity` | int | Channel capacity override for this node |

### Example: `cluster.properties`

```properties
# Production 5-node cluster
cluster.id=prod-events-cluster
cluster.min.nodes=3
cluster.auto.failover=true
cluster.assignment.strategy=RoundRobin

# Watchdog
cluster.health.check.interval=5s
cluster.suspect.threshold=10s
cluster.node.dead.threshold=30s

# Consumer groups
cluster.session.timeout=30s
cluster.consumer.heartbeat.interval=3s
cluster.rebalance.timeout=60s
cluster.cooperative.rebalance=false

# Node definitions
cluster.nodes.0.id=controller-1
cluster.nodes.0.role=ControllerBroker

cluster.nodes.1.id=broker-1
cluster.nodes.1.role=Broker

cluster.nodes.2.id=broker-2
cluster.nodes.2.role=Broker

cluster.nodes.3.id=broker-3
cluster.nodes.3.role=Broker

cluster.nodes.4.id=observer-1
cluster.nodes.4.role=Observer
```

---

## 5. Replication Configuration

Replication settings control data durability and consistency.

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `replication.factor` | int | `1` | Number of copies of each partition across nodes |
| `replication.min.insync.replicas` | int | `1` | Minimum replicas that must acknowledge a write for `Acks=All` |
| `replication.acks` | enum | `Leader` | Acknowledgment mode: `None`, `Leader`, `All` |
| `replication.unclean.leader.election` | bool | `false` | Allow out-of-sync replica to become leader (risks data loss) |
| `replication.lag.max.time` | duration | `10s` | Maximum time a replica can lag before being removed from ISR |
| `replication.fetch.max.bytes` | int | `1048576` | Maximum bytes per replica fetch request (1 MB default) |

### Acks Mode Explained

| Mode | Durability | Latency | Description |
|------|------------|---------|-------------|
| `None` | Lowest | Lowest | Fire-and-forget. No acknowledgment. |
| `Leader` | Medium | Medium | Leader partition acknowledges. Data loss if leader fails before replication. |
| `All` | Highest | Highest | All in-sync replicas must acknowledge. Strongest guarantee. |

### Example: `replication.properties`

```properties
# High-durability replication settings
replication.factor=3
replication.min.insync.replicas=2
replication.acks=All
replication.unclean.leader.election=false
replication.lag.max.time=10s
replication.fetch.max.bytes=2097152
```

---

## 6. Topic Configuration

Topic settings control individual topic behavior and governance.

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `topic.name` | string | derived | Full topic name (overrides domain/aggregate/event derivation) |
| `topic.domain` | string | — | Domain segment (e.g. `inventory`, `orders`) |
| `topic.aggregate` | string | — | Aggregate root that owns this event stream |
| `topic.event.name` | string | — | Event name segment (e.g. `OrderPlaced`) |
| `topic.schema.version` | int | `1` | Major schema version. Increment on breaking changes. |
| `topic.partition.count` | int | `1` | Number of partitions for this topic |
| `topic.replication.factor` | int | `1` | Per-topic replication factor |
| `topic.retention.policy` | string | `7d` | Retention rule: duration (`7d`) or `compact` |
| `topic.owner.service` | string | — | Owning team/service for governance |
| `topic.compacted` | bool | `false` | Enable log compaction (keep latest per key) |
| `topic.tombstone.allowed` | bool | `false` | Allow tombstone (null-value) messages for deletion |
| `topic.compatibility.mode` | enum | `Backward` | Schema compatibility: `None`, `Backward`, `Forward`, `Full` |

### Topic Naming Convention

When `topic.name` is not set, the resolved name is derived as:
```
{domain}.{aggregate}.{event.name}.v{schema.version}
```

Example: `orders.order.OrderPlaced.v1`

### Example: `topic-orders.properties`

```properties
# Orders topic configuration
topic.domain=orders
topic.aggregate=order
topic.event.name=OrderPlaced
topic.schema.version=2
topic.partition.count=12
topic.replication.factor=3
topic.retention.policy=30d
topic.owner.service=order-service
topic.compacted=false
topic.tombstone.allowed=false
topic.compatibility.mode=Backward
```

---

## 7. Consumer Configuration

Consumer settings control how a service subscribes to and processes messages.

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `consumer.topic` | string | — | Topic to consume from |
| `consumer.group.id` | string | — | Consumer group identifier |
| `consumer.delivery.semantics` | enum | `AtLeastOnce` | Delivery guarantee: `AtMostOnce`, `AtLeastOnce`, `ExactlyOnce` |
| `consumer.ack.strategy` | enum | `AfterHandler` | When offset is committed: `BeforeHandler`, `AfterHandler`, `Manual` |
| `consumer.max.concurrency` | int | `1` | Max concurrent message handlers |
| `consumer.preserve.ordering` | bool | `true` | Preserve per-partition-key ordering |
| `consumer.shutdown.drain.timeout` | duration | `30s` | Time to wait for in-progress handlers during shutdown |
| `consumer.auto.commit` | bool | `false` | Auto-commit offsets (at-most-once behavior) |

### Delivery Semantics Explained

| Semantics | Guarantee | Use Case |
|-----------|-----------|----------|
| `AtMostOnce` | May lose messages | Telemetry, metrics, non-critical logging |
| `AtLeastOnce` | No loss, possible duplicates | Business events (use idempotency for dedup) |
| `ExactlyOnce` | No loss, no duplicates | Financial transactions, inventory updates |

### Ack Strategy Explained

| Strategy | Behavior | Semantics |
|----------|----------|-----------|
| `BeforeHandler` | Commit offset before processing | At-most-once |
| `AfterHandler` | Commit offset after successful processing | At-least-once |
| `Manual` | Handler explicitly commits | Exactly-once (with transactional outbox) |

### Example: `consumer-order-processor.properties`

```properties
# Order processing consumer
consumer.topic=orders.order.OrderPlaced.v2
consumer.group.id=order-fulfillment
consumer.delivery.semantics=AtLeastOnce
consumer.ack.strategy=AfterHandler
consumer.max.concurrency=4
consumer.preserve.ordering=true
consumer.shutdown.drain.timeout=30s
consumer.auto.commit=false
```

---

## 8. Retry Policy Configuration

Retry settings control how failed message processing is retried.

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `retry.max.attempts` | int | `3` | Maximum number of retry attempts |
| `retry.base.delay` | duration | `1s` | Initial delay between retries |
| `retry.backoff.mode` | enum | `Exponential` | Backoff strategy: `Fixed`, `Linear`, `Exponential`, `Jitter` |
| `retry.max.delay` | duration | `60s` | Maximum delay cap regardless of backoff |
| `retry.non.retryable.exceptions` | string list | empty | Comma-separated exception type names that should not be retried |
| `retry.dead.letter.on.exhaustion` | bool | `true` | Send to dead-letter queue after all retries exhausted |

### Backoff Mode Explained

| Mode | Formula (attempt n) | Description |
|------|---------------------|-------------|
| `Fixed` | `base_delay` | Same delay every time |
| `Linear` | `base_delay × n` | Linearly increasing delay |
| `Exponential` | `base_delay × 2^n` | Exponentially increasing delay |
| `Jitter` | `base_delay × 2^n × random(0.5, 1.5)` | Exponential with random jitter (prevents thundering herd) |

### Example: `retry.properties`

```properties
# Retry policy for order processing
retry.max.attempts=5
retry.base.delay=2s
retry.backoff.mode=Exponential
retry.max.delay=120s
retry.non.retryable.exceptions=System.ArgumentException,System.FormatException
retry.dead.letter.on.exhaustion=true
```

---

## 9. Duration Format

All duration/time values support human-readable suffixes:

| Suffix | Unit | Example |
|--------|------|---------|
| `ms` | Milliseconds | `500ms` |
| `s` | Seconds | `30s` |
| `m` | Minutes | `5m` |
| `h` | Hours | `1h` |
| `d` | Days | `7d` |
| (none) | Milliseconds | `30000` (= 30 seconds) |

Decimal values are supported: `1.5s` = 1500 milliseconds, `0.5h` = 30 minutes.

---

## 10. Storage Provider Configuration

Storage providers control how events are persisted. By default, events are stored in-memory (volatile). Configure a storage provider for durable persistence.

### General

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `storage.type` | enum | `memory` | Storage backend: `memory`, `file`, `sqlite`, `litedb` |

### File-Based Storage

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `storage.file.data.dir` | string | `./beep-storage` | Root directory for log segment files |
| `storage.file.segment.max.bytes` | long | `104857600` (100 MB) | Maximum bytes per log segment before rolling to a new segment |
| `storage.file.index.interval` | int | `4096` | Bytes between sparse offset index entries |

### SQLite Storage

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `storage.sqlite.connection.string` | string | `Data Source=beep_streams.db` | SQLite connection string (WAL mode enabled automatically) |
| `storage.sqlite.max.batch.size` | int | `500` | Maximum messages per batch insert operation |

### LiteDB Storage

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `storage.litedb.connection.string` | string | `Filename=beep_streams.litedb` | LiteDB connection string |

### Example: File-Based Storage

```properties
# Durable file-based storage
storage.type=file
storage.file.data.dir=/var/data/beep-streams
storage.file.segment.max.bytes=104857600
storage.file.index.interval=4096
```

### Example: SQLite Storage

```properties
# SQLite WAL-mode storage
storage.type=sqlite
storage.sqlite.connection.string=Data Source=./data/streams.db
storage.sqlite.max.batch.size=1000
```

### Example: LiteDB Storage

```properties
# LiteDB embedded storage
storage.type=litedb
storage.litedb.connection.string=Filename=./data/streams.litedb
```

See [StorageProviders.md](StorageProviders.md) for detailed provider comparison and architecture.

---

## 11. Enums Reference

### NodeRole

| Value | Description |
|-------|-------------|
| `Controller` | Cluster brain: metadata, partition assignment, rebalance decisions |
| `Broker` | Data serving: stores and serves messages for assigned partitions |
| `Observer` | Read-only replica for geo-read or analytics workloads |
| `ControllerBroker` | Combined controller + broker (common in small clusters) |

### NodeStatus

| Value | Description |
|-------|-------------|
| `Created` | Node object created but not started |
| `Starting` | Node is initializing |
| `Running` | Node is active and serving |
| `Stopping` | Graceful shutdown in progress |
| `Stopped` | Shutdown complete |
| `Faulted` | Unrecoverable error |
| `Suspect` | Watchdog suspects node failure (no heartbeat) |
| `Dead` | Watchdog confirmed node failure |

### ClusterStatus

| Value | Description |
|-------|-------------|
| `Offline` | Cluster not started |
| `Initializing` | Startup sequence in progress |
| `Running` | All nodes healthy, fully operational |
| `Degraded` | Some nodes down but cluster is operational |
| `Rebalancing` | Partition reassignment in progress |
| `ShuttingDown` | Graceful shutdown in progress |
| `Stopped` | Shutdown complete |
| `Error` | Unrecoverable cluster error |

### AcksMode

| Value | Durability | Latency |
|-------|------------|---------|
| `None` | Lowest | Lowest |
| `Leader` | Medium | Medium |
| `All` | Highest | Highest |

### AssignmentStrategy

| Value | Description |
|-------|-------------|
| `Range` | Contiguous partition ranges per consumer |
| `RoundRobin` | Round-robin all partitions across consumers |
| `Sticky` | Minimize partition movement on rebalance |
| `CooperativeSticky` | Incremental cooperative rebalance |

### DeliverySemantics

| Value | Description |
|-------|-------------|
| `AtMostOnce` | May lose messages, no duplicates |
| `AtLeastOnce` | No loss, possible duplicates |
| `ExactlyOnce` | No loss, no duplicates (requires idempotency + transactional outbox) |

### BackoffMode

| Value | Description |
|-------|-------------|
| `Fixed` | Same delay every retry |
| `Linear` | Linearly increasing delay |
| `Exponential` | Exponentially increasing delay |
| `Jitter` | Exponential with random jitter |

### SchemaCompatibilityMode

| Value | Description |
|-------|-------------|
| `None` | No compatibility check |
| `Backward` | New schema can read old data |
| `Forward` | Old schema can read new data |
| `Full` | Both backward and forward compatible |

---

## 12. Loading Configuration in Code

### From a File

```csharp
// Load a single config file
var config = BeepStreamConfigFile.Load("cluster.properties");

// Access individual values
string clusterId = config.GetString("cluster.id");
int replFactor = config.GetInt("replication.factor", 1);
TimeSpan timeout = config.GetTimeSpan("cluster.session.timeout", TimeSpan.FromSeconds(30));
AcksMode acks = config.GetEnum<AcksMode>("replication.acks", AcksMode.Leader);
```

### From a String

```csharp
var text = @"
cluster.id=test-cluster
replication.factor=2
";
var config = BeepStreamConfigFile.Parse(text);
```

### Async Loading

```csharp
var config = await BeepStreamConfigFile.LoadAsync("cluster.properties");
```

### Build Typed Objects

```csharp
var config = BeepStreamConfigFile.Load("cluster.properties");

// Build typed config objects
BeepStreamClusterConfig clusterConfig = config.ToClusterConfig();
BeepStreamNodeConfig nodeConfig = config.ToNodeConfig();
TopicDescriptor topicDesc = config.ToTopicDescriptor();
SubscriptionDescriptor subDesc = config.ToSubscriptionDescriptor();
StreamRetryPolicy retryPolicy = config.ToRetryPolicy();
```

---

## 13. Merging Multiple Config Files

Config files can be merged. Later values override earlier ones. This supports environment-specific overrides:

```
config/
  base.properties          # Shared defaults
  production.properties    # Production overrides
  local.properties         # Local development overrides
```

```csharp
var baseConfig = BeepStreamConfigFile.Load("config/base.properties");
var envConfig = BeepStreamConfigFile.Load("config/production.properties");

// Merge: production overrides base
var finalConfig = BeepStreamConfigFile.MergeAll(baseConfig, envConfig);

var cluster = BeepStreaming.CreateClusterFromConfig(finalConfig);
```

Or merge into an existing config:
```csharp
baseConfig.Merge(envConfig);
```

---

## 14. Exporting Configuration

Export typed objects back to configuration files:

```csharp
// From a cluster config
var clusterConfig = new BeepStreamClusterConfig { ClusterId = "my-cluster", MinNodes = 3 };
var configFile = BeepStreamConfigFile.FromClusterConfig(clusterConfig);
configFile.Save("exported-cluster.properties");

// From a topic descriptor
var topic = new TopicDescriptor { TopicName = "orders", PartitionCount = 12 };
var topicConfig = BeepStreamConfigFile.FromTopicDescriptor(topic);
topicConfig.Save("topic-orders.properties");

// From a retry policy
var retry = new StreamRetryPolicy { MaxAttempts = 5, BackoffMode = BackoffMode.Jitter };
var retryConfig = BeepStreamConfigFile.FromRetryPolicy(retry);
retryConfig.Save("retry.properties");
```

---

## 15. Factory Methods

The `BeepStreaming` static class is the primary entry point:

| Method | Input | Returns | Description |
|--------|-------|---------|-------------|
| `CreateInMemory()` | — | `IBeepStreamNode` | Single-node, all in-memory |
| `CreateInMemory(options)` | `BeepStreamingOptions` | `IBeepStreamNode` | Single-node with custom deps |
| `CreateCustom(broker)` | `IBrokerAdapter` | `IBeepStreamNode` | Custom transport, InMemory rest |
| `CreateFromConfig(path)` | file path | `IBeepStreamNode` | Single-node from .properties; uses the shared durable runtime when storage or tiering is configured |
| `CreateWithStorage(provider)` | storage provider | `IBeepStreamNode` | Single-node durable runtime from an explicit storage provider |
| `CreateCluster(config)` | `BeepStreamClusterConfig` | `IBeepStreamCluster` | Cluster from typed config |
| `CreateCluster(config, factory)` | config + factory | `IBeepStreamCluster` | Cluster with custom coordinator or `IStreamNodeCoordinator` factory |
| `CreateClusterFromConfig(path)` | file path | `IBeepStreamCluster` | Cluster from .properties file |
| `CreateClusterFromConfig(config)` | `BeepStreamConfigFile` | `IBeepStreamCluster` | Cluster from parsed config |
| `CreateInMemoryCluster(n, rf)` | count, repl | `IBeepStreamCluster` | Quick test cluster |

`CreateInMemory(...)` remains the lightweight broker-only path. `CreateWithStorage(...)` and any tier-enabled or
storage-backed `CreateFromConfig(...)` call now share the same durable single-node runtime bootstrap.

---

## 16. Architecture Overview

```
┌─────────────────────────────────────────────────────────────────────┐
│                        BeepStreaming (Factory)                       │
│  CreateInMemory() │ CreateCluster() │ CreateFromConfig() │ ...      │
└──────────────┬──────────────────────────┬───────────────────────────┘
               │                          │
    ┌──────────▼──────────┐    ┌──────────▼──────────────────────┐
    │  IBeepStreamNode    │    │  IBeepStreamCluster             │
    │  (single node)      │    │  (multi-node orchestrator)      │
    │                     │    │                                  │
    │  ┌───────────────┐  │    │  ┌────────────────────────────┐ │
    │  │ Coordinator   │  │    │  │ ClusterController          │ │
    │  │ (pub/sub +    │  │    │  │ ClusterMetadataStore       │ │
    │  │  pipeline)    │  │    │  │ PartitionAssigner          │ │
    │  └───────────────┘  │    │  │ ReplicationManager(s)      │ │
    └─────────────────────┘    │  │ ReplicaFetcher(s)          │ │
                               │  │ ConsumerGroupCoordinator(s)│ │
                               │  │ ClusterRouter              │ │
                               │  │ BeepStreamingWatchdog      │ │
                               │  │ N × BeepStreamingNode      │ │
                               │  └────────────────────────────┘ │
                               └──────────────────────────────────┘
```

### Component Responsibilities

| Component | Role |
|-----------|------|
| **BeepStreaming** | Static factory — entry point for all creation |
| **BeepStreamConfigFile** | Kafka-style .properties parser and builder |
| **BeepStreamingNode** | Thin wrapper around EventStreamingCoordinator |
| **EventStreamingCoordinator** | Core pub/sub engine with interceptor pipeline |
| **BeepStreamingCluster** | Multi-node orchestrator: lifecycle, failover, routing |
| **ClusterController** | Leader-elected cluster brain: metadata, rebalance |
| **ClusterMetadataStore** | Thread-safe cluster state store |
| **PartitionAssigner** | Stateless partition assignment engine (Range/RoundRobin/Sticky) |
| **ReplicationManager** | Outbound replication from partition leaders |
| **ReplicaFetcher** | Follower fetch loop with exponential backoff |
| **ConsumerGroupCoordinator** | Consumer group lifecycle, offset management, heartbeat |
| **GroupRebalanceProtocol** | Stateless rebalance engine (eager + cooperative) |
| **ClusterRouter** | Routes publish/consume to correct partition leaders |
| **BeepStreamingWatchdog** | Node health monitor: Alive → Suspect → Dead state machine |

---

## Appendix: Complete Configuration Key Reference

### Node Keys (`node.*`)
```
node.id
node.role
node.default.partition.count
node.channel.capacity
node.shutdown.drain.timeout
node.retention.sweep.interval
node.topic.retention.period
node.topic.max.size.bytes
node.topic.compacted
node.topic.replication.factor
```

### Cluster Keys (`cluster.*`)
```
cluster.id
cluster.replication.factor
cluster.min.nodes
cluster.auto.failover
cluster.assignment.strategy
cluster.health.check.interval
cluster.suspect.threshold
cluster.node.dead.threshold
cluster.session.timeout
cluster.consumer.heartbeat.interval
cluster.rebalance.timeout
cluster.cooperative.rebalance
cluster.nodes.{N}.id
cluster.nodes.{N}.role
cluster.nodes.{N}.default.partition.count
cluster.nodes.{N}.channel.capacity
```

### Replication Keys (`replication.*`)
```
replication.factor
replication.min.insync.replicas
replication.acks
replication.unclean.leader.election
replication.lag.max.time
replication.fetch.max.bytes
```

### Topic Keys (`topic.*`)
```
topic.name
topic.domain
topic.aggregate
topic.event.name
topic.schema.version
topic.partition.count
topic.replication.factor
topic.retention.policy
topic.owner.service
topic.compacted
topic.tombstone.allowed
topic.compatibility.mode
```

### Consumer Keys (`consumer.*`)
```
consumer.topic
consumer.group.id
consumer.delivery.semantics
consumer.ack.strategy
consumer.max.concurrency
consumer.preserve.ordering
consumer.shutdown.drain.timeout
consumer.auto.commit
```

### Retry Keys (`retry.*`)
```
retry.max.attempts
retry.base.delay
retry.backoff.mode
retry.max.delay
retry.non.retryable.exceptions
retry.dead.letter.on.exhaustion
```
