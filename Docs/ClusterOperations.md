# Beep Streaming — Cluster Operations Guide

## Overview

This guide covers advanced cluster management: node management, partition rebalancing, replication tuning, consumer group operations, failover, and production deployment patterns.

---

## Table of Contents

1. [Cluster Lifecycle](#1-cluster-lifecycle)
2. [Node Management](#2-node-management)
3. [Partition Assignment & Rebalancing](#3-partition-assignment--rebalancing)
4. [Replication Deep Dive](#4-replication-deep-dive)
5. [Consumer Group Operations](#5-consumer-group-operations)
6. [Watchdog & Failover](#6-watchdog--failover)
7. [Storage Providers in Clusters](#7-storage-providers-in-clusters)
8. [Configuration Layering](#8-configuration-layering)
9. [Production Deployment Patterns](#9-production-deployment-patterns)
10. [Troubleshooting](#10-troubleshooting)

---

## 1. Cluster Lifecycle

### Startup Sequence

When `cluster.StartAsync()` is called, the following 13-step sequence executes:

1. Validate configuration (min nodes, etc.)
2. Create ClusterMetadataStore
3. Create PartitionAssigner
4. Create GroupRebalanceProtocol
5. Create ClusterController (leader-elected)
6. Create initial nodes from config
7. Start each node's EventStreamingCoordinator
8. Register nodes in metadata store
9. Run initial partition assignment (full rebalance)
10. Start ReplicationManager + ReplicaFetcher per node
11. Start ConsumerGroupCoordinator on broker nodes
12. Create ClusterRouter
13. Start BeepStreamingWatchdog

### Graceful Shutdown

```csharp
await cluster.StopAsync();
```

Shutdown sequence:
1. Set status to `ShuttingDown`
2. Stop watchdog
3. Stop all consumer group coordinators
4. Stop all replica fetchers
5. Stop all replication managers
6. Stop all nodes (drain inflight messages)
7. Stop controller
8. Set status to `Stopped`

---

## 2. Node Management

### Recommended Role Pattern

- Use exactly one `ControllerBroker` per cluster as the control-plane leader.
- Use one or more `Broker` nodes for normal partition hosting and client traffic.
- Use `Observer` nodes for passive, monitoring, replay, or analytics-oriented workloads where leadership is not required.

### Operational Boundary

- Node registration and updates change `NodeSpec`, which is then persisted to `beep-node-{nodeId}.json`.
- Node startup reads that persisted JSON as-is.
- Topics are created and managed separately through admin topic operations rather than through node config.
- A node can start with zero topics and stay healthy but idle until topics are created.

### Adding a Node at Runtime

```properties
# new-node.properties
node.id=broker-4
node.role=Broker
node.default.partition.count=4
node.channel.capacity=10000
```

```csharp
var config = BeepStreamConfigFile.Load("new-node.properties");
var nodeConfig = config.ToNodeConfig();
var newNode = await cluster.AddNodeAsync(nodeConfig);
// Automatic rebalance triggered — partitions redistributed
```

### Removing a Node

```csharp
await cluster.RemoveNodeAsync("broker-4");
// Partitions from broker-4 are reassigned to remaining nodes
```

### Forcing a Rebalance

```csharp
await cluster.RebalanceAsync();
```

---

## 3. Partition Assignment & Rebalancing

### Assignment Strategies

Configure in `cluster.properties`:

```properties
# Range: contiguous partition ranges per consumer
cluster.assignment.strategy=Range

# RoundRobin: round-robin all partitions across consumers (default)
cluster.assignment.strategy=RoundRobin

# Sticky: minimize partition movement on rebalance
cluster.assignment.strategy=Sticky

# CooperativeSticky: incremental cooperative rebalance
cluster.assignment.strategy=CooperativeSticky
```

### How Rebalance Triggers

| Trigger | Reason |
|---------|--------|
| Node joins cluster | `RebalanceReason.NodeJoined` |
| Node leaves cluster | `RebalanceReason.NodeLeft` |
| Node fails (watchdog) | `RebalanceReason.NodeFailed` |
| Topic created | `RebalanceReason.TopicCreated` |
| Topic deleted | `RebalanceReason.TopicDeleted` |
| Manual trigger | `RebalanceReason.Manual` |

### Cooperative Rebalance

```properties
cluster.cooperative.rebalance=true
```

With cooperative rebalance enabled:
- Only **moved** partitions are revoked (not all partitions)
- Consumers continue processing unaffected partitions during rebalance
- Reduces rebalance disruption in large clusters

Without cooperative rebalance (eager/stop-the-world):
- All partitions are revoked and reassigned
- Simpler but causes brief processing pause

---

## 4. Replication Deep Dive

### Replication Configuration

```properties
# Number of copies of each partition
replication.factor=3

# Minimum replicas that must ack a write for acks=All
replication.min.insync.replicas=2

# Ack mode: None, Leader, All
replication.acks=All

# Allow out-of-sync replica to become leader (RISKY: data loss)
replication.unclean.leader.election=false

# Max time a replica can lag before removal from ISR
replication.lag.max.time=10s

# Max bytes per fetch request from follower to leader
replication.fetch.max.bytes=1048576
```

### ISR (In-Sync Replicas)

Each partition has:
- **Leader**: Handles all reads and writes
- **Followers**: Replicate from the leader
- **ISR Set**: Followers that are caught up (within `replication.lag.max.time`)

A follower is removed from ISR if it falls behind by more than `replication.lag.max.time`.

### Durability Profiles

| Profile | replication.factor | min.insync.replicas | acks | Durability | Latency |
|---------|-------------------|--------------------|----- |------------|---------|
| Dev/Test | 1 | 1 | Leader | Low | Lowest |
| Standard | 2 | 1 | Leader | Medium | Low |
| High-Availability | 3 | 2 | All | High | Medium |
| Maximum Durability | 3 | 3 | All | Maximum | Higher |

### Unclean Leader Election

```properties
# DEFAULT: false (safe) — only ISR members can become leader
replication.unclean.leader.election=false

# DANGEROUS: true — allows out-of-sync replica to become leader
# Use only if availability is more important than data consistency
replication.unclean.leader.election=true
```

---

## 5. Consumer Group Operations

### Consumer Group Configuration

```properties
# Session timeout — consumer considered dead after this
cluster.session.timeout=30s

# Heartbeat check interval
cluster.consumer.heartbeat.interval=3s

# Max rebalance wait time
cluster.rebalance.timeout=60s
```

### Consumer Group Lifecycle

1. **Empty** — No members
2. **PreparingRebalance** — New member joined, waiting for all members
3. **CompletingRebalance** — Members received partition assignments
4. **Stable** — All members assigned, processing
5. **Dead** — Group has been removed

### Multiple Consumer Groups

Different services can independently consume the same topic:

```properties
# consumer-fulfillment.properties
consumer.topic=orders
consumer.group.id=fulfillment-service
consumer.max.concurrency=4

# consumer-analytics.properties
consumer.topic=orders
consumer.group.id=analytics-service
consumer.max.concurrency=2

# consumer-notification.properties
consumer.topic=orders
consumer.group.id=notification-service
consumer.max.concurrency=1
```

Each group tracks its own offsets independently.

---

## 6. Watchdog & Failover

### Watchdog Configuration

```properties
# Health check interval
cluster.health.check.interval=5s

# Time before marking node as Suspect
cluster.suspect.threshold=10s

# Time before marking Suspect node as Dead
cluster.node.dead.threshold=30s

# Enable automatic failover
cluster.auto.failover=true
```

### State Machine: Alive → Suspect → Dead

```
                  ┌──────────────────┐
    heartbeat OK  │     Alive        │
    ◄─────────────│   (Running)      │
                  └────────┬─────────┘
                           │ no heartbeat > suspect.threshold
                           ▼
                  ┌──────────────────┐
    heartbeat OK  │     Suspect      │──────► recovered → Alive
    ◄─────────────│                  │
                  └────────┬─────────┘
                           │ no heartbeat > node.dead.threshold
                           ▼
                  ┌──────────────────┐
                  │      Dead        │──────► failover triggered
                  │                  │       (partition reassignment)
                  └──────────────────┘
```

### Failover Process

When a node is declared Dead:
1. Watchdog fires `NodeDeclaredDead` event
2. Cluster calls `HandleNodeFailureAsync(nodeId)`
3. Node marked as Dead in metadata
4. Partition assignment recalculated:
   - ISR followers promoted to leaders for affected partitions
   - Remaining brokers receive reassigned partitions
5. Replication stopped for dead node
6. Consumer groups rebalanced

---

## 7. Storage Providers in Clusters

### Overview

Each node in a cluster can use an `IStreamStorageProvider` for durable message persistence. When a storage provider is configured, messages survive node restarts and the replication layer reads from the durable log rather than in-memory channels.

### Configuring Storage per Node

All nodes in a cluster share the same `storage.type` from the cluster config:

```properties
cluster.id=durable-cluster
cluster.min.nodes=3

# All nodes use file-based storage
storage.type=file
storage.file.data.dir=./data/streams
storage.file.segment.max.bytes=104857600
```

Each node stores data in a subdirectory: `{data.dir}/{node.id}/`.

### Failover with Durable Storage

When a node fails with durable storage:

1. **Partition reassignment** — ISR followers are promoted to leader as usual
2. **Recovery on restart** — When the failed node restarts, it reads its local storage to rebuild state
3. **Replica catch-up** — The restarted node's ReplicaFetcher reads from current leaders to close the gap
4. **No data loss** — Acknowledged messages on disk survive the crash

Without durable storage (in-memory), a node restart loses all partition data and must fully replicate from peers.

### Storage Provider Recommendations

| Cluster Size | Storage Provider | Notes |
|-------------|-----------------|-------|
| Development (1 node) | `memory` | Fast iteration, no persistence needed |
| Small (1–3 nodes) | `sqlite` | Simple, embedded, WAL mode handles concurrent reads |
| Production (3+ nodes) | `file` | Best throughput, Kafka-style segment management |
| Embedded / IoT | `litedb` | Minimal footprint, document-oriented |

### Mixed-Mode (Not Recommended)

All nodes in a cluster should use the same storage provider to ensure consistent behavior during failover and replication. Mixed-mode (some nodes file, some SQLite) is not validated and may cause unexpected behavior during partition reassignment.

See [StorageProviders.md](StorageProviders.md) for detailed provider configuration and custom implementations.

---

## 8. Configuration Layering

### Environment-Based Config

```
config/
├── base.properties           # Shared defaults
├── development.properties    # Dev overrides
├── staging.properties        # Staging overrides
└── production.properties     # Production overrides
```

`base.properties`:
```properties
cluster.health.check.interval=10s
cluster.auto.failover=true
replication.acks=Leader
cluster.assignment.strategy=RoundRobin
```

`production.properties`:
```properties
# Override for production
cluster.health.check.interval=5s
replication.factor=3
replication.min.insync.replicas=2
replication.acks=All
cluster.min.nodes=3
```

Load with merge:
```csharp
var env = Environment.GetEnvironmentVariable("BEEP_ENV") ?? "development";
var config = BeepStreamConfigFile.MergeAll(
    BeepStreamConfigFile.Load("config/base.properties"),
    BeepStreamConfigFile.Load($"config/{env}.properties")
);
var cluster = BeepStreaming.CreateClusterFromConfig(config);
```

### Config per Component

```properties
# All configs can be in one file or split:
# cluster.properties   — cluster + replication
# topic-orders.properties  — per-topic
# consumer-fulfillment.properties  — per-consumer
# retry.properties  — retry policy
```

---

## 9. Production Deployment Patterns

### Small Cluster (3 nodes)

```properties
cluster.id=prod-small
cluster.min.nodes=2
replication.factor=2
replication.min.insync.replicas=1
replication.acks=Leader

cluster.nodes.0.id=node-0
cluster.nodes.0.role=ControllerBroker
cluster.nodes.1.id=node-1
cluster.nodes.1.role=Broker
cluster.nodes.2.id=node-2
cluster.nodes.2.role=Broker
```

### Medium Cluster (5 nodes, dedicated controller)

```properties
cluster.id=prod-medium
cluster.min.nodes=3
replication.factor=3
replication.min.insync.replicas=2
replication.acks=All

cluster.nodes.0.id=ctrl-1
cluster.nodes.0.role=Controller
cluster.nodes.1.id=broker-1
cluster.nodes.1.role=Broker
cluster.nodes.2.id=broker-2
cluster.nodes.2.role=Broker
cluster.nodes.3.id=broker-3
cluster.nodes.3.role=Broker
cluster.nodes.4.id=broker-4
cluster.nodes.4.role=Broker
```

### High-Availability Pattern

```properties
cluster.min.nodes=3
replication.factor=3
replication.min.insync.replicas=2
replication.acks=All
replication.unclean.leader.election=false
cluster.auto.failover=true
cluster.suspect.threshold=5s
cluster.node.dead.threshold=15s
```

---

## 10. Troubleshooting

### Common Issues

| Symptom | Cause | Solution |
|---------|-------|----------|
| Cluster stays in `Initializing` | Not enough nodes | Check `cluster.min.nodes` matches `cluster.nodes.*` count |
| Node goes `Suspect` frequently | Network/processing latency | Increase `cluster.suspect.threshold` |
| Slow produce with `acks=All` | Waiting for all replicas | Reduce `replication.factor` or switch to `acks=Leader` |
| Consumer group stuck in `PreparingRebalance` | Member not joining | Check `cluster.rebalance.timeout` |
| High replication lag | Follower overloaded | Increase `replication.fetch.max.bytes` |
| Data loss on leader failure | `acks=None` or `acks=Leader` | Switch to `acks=All` with `min.insync.replicas >= 2` |

### Diagnostic Checks

```csharp
// Check cluster status
Console.WriteLine($"Status: {cluster.Status}");

// Check node health
var health = cluster.GetHealth();
foreach (var nodeHealth in health.NodeSnapshots)
{
    Console.WriteLine($"  {nodeHealth.NodeId}: {nodeHealth.Status}" +
        (nodeHealth.ErrorMessage != null ? $" ERROR: {nodeHealth.ErrorMessage}" : ""));
}

// Check partition assignments
var metadata = cluster.GetMetadata();
foreach (var a in metadata.Assignments)
{
    Console.WriteLine($"  {a.Topic}[{a.Partition}] leader={a.LeaderNodeId} " +
        $"replicas=[{string.Join(",", a.ReplicaNodeIds)}] " +
        $"isr=[{string.Join(",", a.IsrNodeIds)}]");
}
```
