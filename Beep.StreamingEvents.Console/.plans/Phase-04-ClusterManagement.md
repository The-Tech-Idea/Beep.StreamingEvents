# Phase 4 — Cluster Management

**Goal**: Bootstrap and administer multi-node clusters. Each extra node is a separate process
(or Docker container) that joins via seed address(es). Controller election, partition rebalancing,
and node decommission are all manageable from the CLI.

**Estimated effort**: 5 days  
**Prerequisite**: Phase 1 (node lifecycle), Phase 2 (topics). `BeepStreamingCluster` and
`ClusterController` must be wired into `PlatformHost`.

---

## Command Tree

```
beep-stream cluster init                      Bootstrap the first controller node
beep-stream cluster join   --seeds <addr,...>  Join existing cluster as broker or replica
beep-stream cluster status                     High-level cluster summary
beep-stream cluster nodes list                 Table of all nodes
beep-stream cluster nodes add    <addr>        Register a new broker
beep-stream cluster nodes remove <nodeId>      Decommission (drain then remove)
beep-stream cluster leader                     Current leader + epoch
beep-stream cluster rebalance                  Trigger partition rebalance
beep-stream cluster failover <nodeId>          Force failover for a specific node's partitions
beep-stream cluster topology                   ASCII topology tree
```

---

## Command Details

### `cluster init`

Sets up the first node as a `ControllerBroker`. Writes a cluster ID and epoch to the metadata store.

```
Options:
  --cluster-id <id>    Override generated cluster ID
  --storage   <prov>   Storage provider (propagated to all later join nodes)
```

Output:
```
✓ Cluster beep-cluster-a1b2c3 initialised
  Controller : node-01
  Epoch      : 1
  Storage    : postgres
```

### `cluster join`

Adds this node to an existing cluster. Contacts the seed controller to receive partition assignments.

```
--seeds       <addr,...>  Comma-separated list of controller addresses
--node-id     <id>        Override node ID for this joining node
--role        Broker|Replica
```

### `cluster status`

```
Cluster: beep-cluster-a1b2c3   Epoch: 4   Nodes: 3   Topics: 5   Partitions: 9
  ✓  3/3 nodes healthy
  ⚠  Consumer lag > 100 on topic orders.created partition 1
```

### `cluster nodes list`

```
Cluster Nodes
┌──────────┬─────────────────────┬──────────┬────────┬───────────────────┬────────────────────┐
│ Node ID  │ Address             │ Role     │ Status │ Partitions        │ Last Seen          │
├──────────┼─────────────────────┼──────────┼────────┼───────────────────┼────────────────────┤
│ node-01  │ 10.0.0.1:9090       │ Controller│ ✓     │ orders(0,1)      │ 2026-03-24 13:42   │
│ node-02  │ 10.0.0.2:9090       │ Broker   │ ✓     │ orders(2,3)      │ 2026-03-24 13:42   │
│ node-03  │ 10.0.0.3:9090       │ Replica  │ ○     │ syncing lag=42   │ 2026-03-24 13:41   │
└──────────┴─────────────────────┴──────────┴────────┴───────────────────┴────────────────────┘
```

### `cluster nodes remove <nodeId>`

1. Marks the node as `Decommissioning`.
2. Triggers `ClusterController.ReassignPartitions` to migrate its partitions to remaining nodes.
3. Waits for all partitions to drain (live spinner showing reassignment progress).
4. Removes the node from `ClusterMetadataStore`.

### `cluster leader`

```
Leader: node-01   Epoch: 4   Since: 2026-03-24 11:00:00 UTC
```

### `cluster rebalance`

Calls `ClusterController.TriggerRebalance`. Renders a before/after partition assignment diff:

```
Rebalancing partitions...
  Before: node-01 → orders(0,1,2,3)  node-02 → payments(0,1)
  After:  node-01 → orders(0,1)      node-02 → orders(2,3) payments(0,1)
✓ Rebalance complete.
```

### `cluster topology`

Spectre `Tree` widget, colour-coded by status:

```
Cluster: beep-cluster-a1b2c3  (epoch 4)
├── [CONTROLLER] node-01  ● Running
│   ├── orders.created     partitions 0, 1
│   └── payments.processed partition 0
├── [BROKER]     node-02  ● Running
│   ├── orders.created     partitions 2, 3
│   └── payments.processed partition 1
└── [REPLICA]    node-03  ○ Syncing
    ├── orders.created     (replica of 0, 1)
    └── lag: 42 messages
```

---

## Multi-Node Docker Compose Templates

### `docker-compose.cluster.yml` (PostgreSQL-backed)

```yaml
version: "3.9"

services:
  node-01:
    build:
      context: ..
      dockerfile: Beep.StreamingEvents.Console/Dockerfile
    environment:
      BEEP_NODE_ID: node-01
      BEEP_ROLE: ControllerBroker
      BEEP_STORAGE_PROVIDER: postgres
      BEEP_STORAGE_POSTGRES_CONNSTR: "Host=db;Database=beep;Username=beep;Password=secret"
    command: daemon
    ports: ["9090:9090"]
    depends_on: [db]

  node-02:
    build:
      context: ..
      dockerfile: Beep.StreamingEvents.Console/Dockerfile
    environment:
      BEEP_NODE_ID: node-02
      BEEP_ROLE: Broker
      BEEP_CLUSTER_SEEDS: "node-01:9090"
      BEEP_STORAGE_PROVIDER: postgres
      BEEP_STORAGE_POSTGRES_CONNSTR: "Host=db;Database=beep;Username=beep;Password=secret"
    command: daemon
    depends_on: [node-01]

  node-03:
    build:
      context: ..
      dockerfile: Beep.StreamingEvents.Console/Dockerfile
    environment:
      BEEP_NODE_ID: node-03
      BEEP_ROLE: Replica
      BEEP_CLUSTER_SEEDS: "node-01:9090"
      BEEP_STORAGE_PROVIDER: postgres
      BEEP_STORAGE_POSTGRES_CONNSTR: "Host=db;Database=beep;Username=beep;Password=secret"
    command: daemon
    depends_on: [node-01]

  db:
    image: postgres:17-alpine
    environment:
      POSTGRES_DB: beep
      POSTGRES_USER: beep
      POSTGRES_PASSWORD: secret
    volumes: [pgdata:/var/lib/postgresql/data]

volumes:
  pgdata:
```

### `docker-compose.cluster.redis.yml` (Redis-backed)

Same 3-node structure with:
```yaml
  BEEP_STORAGE_PROVIDER: redis
  BEEP_STORAGE_REDIS_CONNSTR: "redis:6379"
```
Plus a `redis:7-alpine` service.

### `docker-compose.cluster.sqlserver.yml` (SQL Server-backed)

Same 3-node structure with:
```yaml
  BEEP_STORAGE_PROVIDER: sqlserver
  BEEP_STORAGE_SQLSERVER_CONNSTR: "Server=db;Database=beep;User=sa;Password=Beep@Secret1"
```
Plus `mcr.microsoft.com/mssql/server:2022-latest`.

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Cluster/ClusterInitCommand.cs` | Bootstrap controller, write cluster metadata |
| `Commands/Cluster/ClusterJoinCommand.cs` | Join as broker/replica via seeds |
| `Commands/Cluster/ClusterStatusCommand.cs` | Summary panel |
| `Commands/Cluster/ClusterNodesListCommand.cs` | Node table |
| `Commands/Cluster/ClusterNodesAddCommand.cs` | Register new node |
| `Commands/Cluster/ClusterNodesRemoveCommand.cs` | Drain + decommission |
| `Commands/Cluster/ClusterLeaderCommand.cs` | Leader query |
| `Commands/Cluster/ClusterRebalanceCommand.cs` | Trigger + show diff |
| `Commands/Cluster/ClusterFailoverCommand.cs` | Force failover |
| `Commands/Cluster/ClusterTopologyCommand.cs` | Spectre Tree renderer |
| `Rendering/ClusterTopologyRenderer.cs` | Tree + node status colouring |

---

## Deliverables Checklist

- [ ] `Commands/Cluster/` — 10 command classes
- [ ] `Rendering/ClusterTopologyRenderer.cs`
- [ ] `docker-compose.cluster.yml`
- [ ] `docker-compose.cluster.redis.yml`
- [ ] `docker-compose.cluster.sqlserver.yml`
- [ ] `templates/beep-stream.service` updated for cluster seed env vars
- [ ] All cluster commands registered in root `CommandApp`

---

## Acceptance Criteria

1. `docker compose -f docker-compose.cluster.yml up` starts 3 nodes; all show `✓ Running`.
2. `beep-stream cluster topology` renders the Spectre tree with all 3 nodes.
3. `beep-stream cluster nodes remove node-03` drains its partitions and exits 0.
4. `beep-stream cluster rebalance` triggers rebalance and shows before/after diff.
5. `beep-stream cluster leader` returns `node-01` with epoch > 0.
6. Stopping node-01 container causes `beep-stream cluster leader` to return `node-02` (failover).
