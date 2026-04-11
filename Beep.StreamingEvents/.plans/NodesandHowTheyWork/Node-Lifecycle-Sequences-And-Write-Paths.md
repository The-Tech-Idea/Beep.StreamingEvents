# Node Lifecycle Sequences and Write Paths

**Date**: 2026-04-08  
**Scope**: Current and target write paths for node registration, join, heartbeat, failure, removal, and probe-driven status refresh

---

## Purpose

This document sharpens Phase 01 one step further by answering a practical implementation question:

> When a node joins, fails, drains, restarts, or is removed, which subsystem is allowed to write which state?

The previous planning artifacts already define:

- system-level comparison in [Standards-Comparison-Matrix.md](Standards-Comparison-Matrix.md)
- file-level subsystem boundaries in [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md)
- field-level ownership in [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md)

This document adds the sequence and mutation layer on top of those.

---

## Current write-path subsystems

### 1. Config and bootstrap persistence

Current write surfaces:

- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)
- [INodeRepository.cs](../../Engine/INodeRepository.cs)
- [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs)
- [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs)

Writes today:

- node config files or DB-backed node config records
- admin-authored node role and storage settings
- cluster seed and replication defaults for registered nodes

### 2. Controller metadata authority

Current write surfaces:

- [ClusterController.cs](../../Engine/ClusterController.cs)
- [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs)
- [EngineModels.cs](../../Engine/EngineModels.cs)

Writes today:

- node registrations
- node status in cluster metadata
- partition assignments
- consumer-group coordinator ownership

### 3. Runtime node process state

Current write surfaces:

- [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs)
- [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs)

Writes today:

- local `NodeStatus`
- node start and stop lifecycle
- local partition assignment tracking on node instances

### 4. Operator projection and remote-node inventory

Current write surfaces:

- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)
- [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs)
- [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs)
- [INodeRepository.cs](../../Engine/INodeRepository.cs)

Writes today:

- registered remote-node inventory
- probe-driven status summaries
- operator-facing label, URL, and convenience metadata

---

## Current sequence matrix

| Lifecycle operation | Current entry points | Current writes | Current seam or ambiguity | Phase 01 target |
| --- | --- | --- | --- | --- |
| Admin register node | [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) `RegisterNodeAsync` | Writes config record through `SaveNodeConfigAsync`; writes operator inventory through `UpsertNodeAsync` | Admin registration creates config and projection, but does not create authoritative cluster membership | Keep as bootstrap and operator registration only; do not let it imply active membership |
| Runtime join into a running cluster | [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) `AddNodeAsync` and `AddNodeInternalAsync` | Starts node runtime; inserts node into `_nodes`; writes [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs) registration directly; if controller is active also calls [ClusterController.cs](../../Engine/ClusterController.cs) `RegisterNodeAsync`, which writes the same metadata again; triggers rebalance and replication wiring | The active-controller join path writes the same metadata plane twice because [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) constructs [ClusterController.cs](../../Engine/ClusterController.cs) with the same metadata instance and then writes through both surfaces | Route authoritative membership creation through one controller-owned path only |
| Cluster startup node creation | [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) `StartAsync` → `AddNodeInternalAsync` | Starts runtime nodes; writes metadata registrations; then runs initial rebalance and replication setup | Startup join and post-start join share the same low-level write path, but startup intentionally skips controller registration while post-start join does not | Keep one canonical membership-creation flow with explicit startup semantics |
| Heartbeat refresh | [ClusterController.cs](../../Engine/ClusterController.cs) `HeartbeatAsync`; [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs) `UpdateNodeHeartbeat` | Updates `LastHeartbeat` in metadata only | Good directionally, but heartbeat evidence is still coupled to `NodeStatus` transitions rather than a separate membership state | Keep heartbeat writes in controller metadata only |
| Failure detection via controller loop | [ClusterController.cs](../../Engine/ClusterController.cs) `RunHeartbeatMonitorAsync` | Updates metadata status to `Faulted`; reassigns partitions and consumer groups through `HandleNodeFailureAsync` | Controller loop already performs membership-like actions, but uses `NodeStatus` as the authority field | Move to explicit membership-state transitions plus fenced failover semantics |
| Failure detection via watchdog | [BeepStreamingWatchdog.cs](../../Engine/BeepStreamingWatchdog.cs) | Updates metadata status from `Running -> Suspect -> Dead` and invokes cluster failover callback | Watchdog writes the same metadata authority surface as the controller. This means health and membership are still partially fused | Limit watchdog to health evidence and escalation input, not final membership truth |
| Cluster-side failover handling | [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) `HandleNodeFailureAsync` | Updates metadata to `Dead`; reassigns partitions and groups; stops replication and coordinators; reapplies assignments | Cluster orchestrator is writing authority state and operational side effects together | Keep orchestration here, but move final authority transitions behind a dedicated membership service or controller path |
| Graceful remove from running cluster | [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) `RemoveNodeAsync` | Marks metadata status as `Stopped`; stops runtime; deregisters metadata entry; removes assignments; reassigns groups; rebalances remaining nodes | There is no first-class drain state; graceful remove jumps directly to stop and deregister | Add explicit `Draining` workflow before removal |
| Admin remove node | [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) `RemoveNodeAsync` | Removes operator inventory and config persistence | Admin remove works only on repository state; it is not the same thing as removing a live cluster member | Keep repository cleanup separate from controller-owned membership removal |
| Probe refresh of remote nodes | [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs) | Updates repository status fields through `UpdateStatus` / `UpdateNodeStatusAsync` | Good for projection, but the status vocabulary overlaps with live membership semantics | Keep as projection-only and rename or separate fields if needed |
| Runtime local stop | [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs) `StopAsync` | Updates local node runtime `NodeStatus` to `Stopping` then `Stopped` | Good local behavior, but current cluster code separately writes metadata status, so there is no single authority boundary | Runtime should emit health and lifecycle facts, while metadata decides membership transitions |
| Restart | Current restart is effectively stop plus add or startup recreation | Reuses config/bootstrap plus runtime join path | There is no explicit incarnation or epoch fence, so restart is identity reuse without stale-member protection | Add explicit incarnation or node epoch before code changes |
| Drain | No first-class drain operation today | No dedicated writes; graceful remove approximates it by writing `Stopped` and then deregistering | Missing workflow | Add a dedicated controller-owned `Draining` transition and handoff sequence |

---

## Concrete current sequences

### A. Admin registration sequence today

1. [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) accepts a [NodeSpec.cs](../../Engine/NodeSpec.cs).
2. It maps the spec to [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs).
3. It persists config through [INodeRepository.cs](../../Engine/INodeRepository.cs) `SaveNodeConfigAsync`.
4. It maps the same spec to [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs).
5. It persists the operator inventory record through `UpsertNodeAsync`.

This is a valid bootstrap and operator-registration path, but it is not an active-membership path.

### B. Runtime join sequence today

1. [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) `AddNodeAsync` calls `AddNodeInternalAsync`.
2. `AddNodeInternalAsync` creates and starts a [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs).
3. The cluster inserts the node into `_nodes`.
4. The cluster writes a [NodeRegistration](../../Engine/EngineModels.cs) directly into [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs).
5. If a controller is active, the cluster also calls [ClusterController.cs](../../Engine/ClusterController.cs) `RegisterNodeAsync`, which writes the same metadata store again.
6. The cluster triggers rebalance, applies assignments, and starts replication and group-coordinator services.

This is the clearest current seam. Membership creation is not yet centralized behind a single authority path.

### C. Failure sequence today

There are currently two health-to-failover paths:

#### Controller heartbeat monitor path

1. [ClusterController.cs](../../Engine/ClusterController.cs) checks `LastHeartbeat` in metadata.
2. If silence exceeds threshold, it writes metadata status `Faulted`.
3. It calls `HandleNodeFailureAsync`.
4. Failover logic reassigns partitions and consumer-group coordinators.

#### Watchdog path

1. [BeepStreamingWatchdog.cs](../../Engine/BeepStreamingWatchdog.cs) checks the same `LastHeartbeat` values.
2. It writes metadata status `Running -> Suspect -> Dead`.
3. It invokes the cluster failover callback.

This means health monitoring and membership authority are still split across two writers.

### D. Graceful remove sequence today

1. [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) writes metadata status `Stopped`.
2. It stops replication and group-coordinator services for the node.
3. It stops the node runtime.
4. It deregisters the node from metadata.
5. It removes assignments and reassigns consumer groups.
6. It rebalances remaining nodes.

This is useful operationally, but it is not a true drain sequence because there is no intermediate controller-owned `Draining` state.

---

## Main planning conclusions from the current write paths

### 1. Join is not yet a single authoritative controller-owned mutation

The runtime join flow currently writes the cluster metadata store directly and then also writes through the controller path when a controller is active.

That should be collapsed into one authority path.

### 2. Health and membership are still overloaded onto `NodeStatus`

Current status values already include runtime lifecycle states and cluster health/failure states such as:

- `Created`
- `Starting`
- `Running`
- `Stopping`
- `Stopped`
- `Suspect`
- `Dead`
- `Faulted`

That is why the Phase 01 plan now separates runtime status from membership state.

### 3. Probe-driven operator status is already a separate write path

This is good. It means the codebase already has the shape needed to keep operator projection separate from membership authority.

The remaining work is to make that separation explicit in the models and contracts.

### 4. Drain is the biggest missing lifecycle workflow

The code has:

- bootstrap registration
- runtime join
- heartbeat refresh
- failure-driven reassignment
- graceful removal

It does not yet have a first-class drain or fenced restart workflow.

---

## Phase 01 target write-path rules

Phase 01 should enforce these rules:

1. **Config/bootstrap writes config only.**
   - It can declare intended identity and startup settings.
   - It cannot declare active membership by itself.

2. **Controller-owned membership flow writes authoritative membership state.**
   - Join, drain, removal, incarnation refresh, and accepted endpoint changes should go through one path.

3. **Runtime nodes emit health and lifecycle facts.**
   - Runtime-local status should not directly redefine controller membership state.

4. **Operator registry writes projection only.**
   - Probe failures and remote-node inventory changes must not mutate authoritative membership state.

5. **Failover is triggered by evidence, but authority stays centralized.**
   - Watchdog and controller loops can raise failure evidence.
   - Only one authority surface should commit the membership transition.

---

## Review gate before code changes

For every Phase 01 edit, ask:

1. Is this write happening in config/bootstrap, controller metadata, runtime health, or operator projection?
2. Is this the only subsystem allowed to write that fact?
3. Does this sequence produce a clearer join, drain, restart, fail, or remove path than the current one?
4. Does it reduce duplicate writes to the same logical state?

If not, the refactor is probably moving code around without actually sharpening the node model.
