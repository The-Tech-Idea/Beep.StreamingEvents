# Canonical Node Contract and State Ownership

**Date**: 2026-04-08  
**Scope**: Canonical node identity fields, state ownership boundaries, and explicit transition authority for Phase 01

---

## Purpose

This document turns Phase 01 from a general refactor goal into a concrete contract.

It answers four implementation questions:

1. Which fields are part of the canonical node identity?
2. Which fields are authoritative cluster-membership state versus operator projection state?
3. Which fields should come from config/bootstrap and which must only come from controller-owned metadata?
4. Which transitions are valid for join, drain, restart, failure, and removal?

Use this together with [Phase-01-Node-Identity-And-Membership-Plan.md](Phase-01-Node-Identity-And-Membership-Plan.md) and [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md).

For the concrete current write sequences that motivated these ownership rules, see [Node-Lifecycle-Sequences-And-Write-Paths.md](Node-Lifecycle-Sequences-And-Write-Paths.md).

---

## Current seam that Phase 01 must fix

The codebase currently has two different levels of node modeling:

- **Runtime and controller side** already use typed fields such as `NodeRole`, `NodeStatus`, and `NodeRegistration`.
- **Admin, config, and repository side** still use string-heavy models such as [NodeSpec.cs](../../Engine/NodeSpec.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), and [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs).

That means the same node is currently described through different contracts depending on where the code touches it. Phase 01 should remove that ambiguity.

---

## Canonical Contract Categories

The contract should be split into four categories with different authority rules.

### 1. Static node configuration

Fields that define how a node intends to start.

- `NodeId`
- `ClusterId`
- `Role`
- `AdvertisedEndpoint`
- storage/backend settings
- seed list and replication defaults

These belong to config/bootstrap, but once the node joins the cluster, the controller-owned membership plane becomes authoritative for active membership facts.

### 2. Membership authority state

Fields that define whether the cluster currently recognizes this node as a live member.

- `NodeId`
- `ClusterId`
- `Role`
- `MembershipState`
- `Incarnation` or `NodeEpoch`
- `RegisteredAt`
- `LastHeartbeat`
- accepted active endpoint

These should be controller-owned and persisted in the authoritative metadata plane.

### 3. Runtime health state

Fields that reflect the node's current process or service health.

- runtime `NodeStatus`
- health snapshot values
- local uptime
- degraded or healthy status

These originate at the node runtime and can be projected into metadata and admin surfaces, but they are not the same thing as membership state.

### 4. Operator projection state

Fields that exist to make admin and UI workflows easier.

- `Label`
- `Url`
- `LeaderUrl`
- display summaries
- probe timestamps and operator-discovery metadata

These are useful, but they must not act as the authoritative source for cluster membership.

---

## Canonical Field Matrix

| Field | Target type | Current locations | Authority owner | Persist where | Phase 01 direction |
| --- | --- | --- | --- | --- | --- |
| `NodeId` | `string` | [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs), [NodeSpec.cs](../../Engine/NodeSpec.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs), [EngineModels.cs](../../Engine/EngineModels.cs) | Config/bootstrap for declaration, controller metadata for accepted live membership | Config, metadata, projection | Keep one canonical meaning everywhere. This is the stable identity key. |
| `ClusterId` | `string` | Cluster spec and config path today; not carried through the full node/admin model set | Config/bootstrap on startup, controller metadata after join validation | Config, metadata, optional projection | Add it across the canonical node contract so membership is cluster-scoped instead of node-only. |
| `Role` | `NodeRole` | Typed in runtime and metadata, string in admin/config records | Config/bootstrap declares intended role, metadata stores accepted role | Config, metadata, projection | Remove string drift from admin and repository models. |
| `AdvertisedEndpoint` | `string` or dedicated endpoint value object | `Url` in [NodeSpec.cs](../../Engine/NodeSpec.cs), `Url` in [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), `Endpoint` in [EngineModels.cs](../../Engine/EngineModels.cs) | Controller metadata for active endpoint, config/bootstrap for initial declaration | Config, metadata, projection | Normalize the name and meaning. `Url` and `Endpoint` should not be two separate concepts. |
| `MembershipState` | enum | [EngineModels.cs](../../Engine/EngineModels.cs), [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) | Controller metadata only | Metadata, projection | Phase 01 checkpoint landed. Membership state now exists separately from runtime status and is projected outward without making probes authoritative. |
| `Incarnation` or `NodeEpoch` | `long` | [EngineModels.cs](../../Engine/EngineModels.cs), [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) | Controller metadata only | Metadata, projection | Phase 01 checkpoint landed. Incarnations are controller-assigned and stale re-registrations are rejected. |
| `RegisteredAt` | `DateTime` or `DateTimeOffset` | [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), [EngineModels.cs](../../Engine/EngineModels.cs) | Controller metadata | Metadata, projection | Keep as authority-owned registration time, not UI-only decoration. |
| `LastHeartbeat` | `DateTime` or `DateTimeOffset` | [EngineModels.cs](../../Engine/EngineModels.cs), cluster and watchdog flows | Node runtime emits, metadata stores | Metadata, projection | Keep it out of config and treat it as controller-side liveness evidence. |
| `RuntimeStatus` | `NodeStatus` | Typed in [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs), mirrored in [EngineModels.cs](../../Engine/EngineModels.cs), string in [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) | Node runtime, projected outward | Metadata, projection | Separate this from membership state. A node can be unhealthy without immediately changing membership authority. |
| `Label` | `string` | [NodeSpec.cs](../../Engine/NodeSpec.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) | Operator projection only | Projection and config if desired | Keep optional and clearly non-authoritative. |
| `LeaderUrl` | `string?` | [NodeSpec.cs](../../Engine/NodeSpec.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) | Projection only | Projection | This should not be part of the canonical identity contract. It is derived topology information. |
| Storage/runtime provider fields | typed config fields plus provider-specific extras | [NodeSpec.cs](../../Engine/NodeSpec.cs), [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs), [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs) | Config/bootstrap | Config and config-record persistence | Keep these in the node config contract, but do not mix them into live membership authority semantics. |

---

## Ownership Rules

### Config/bootstrap owns

- node declaration
- intended role
- cluster seed wiring
- storage/runtime settings
- initial endpoint declaration

### Controller metadata owns

- accepted active membership
- membership state
- incarnation or epoch
- registration timestamp
- heartbeat-driven liveness record

### Node runtime owns

- local process status
- health snapshot
- uptime
- emitted heartbeats

### Operator registry owns

- discovery cache
- labels and convenience display fields
- probe-derived summaries
- non-authoritative remote-node inventory

If a field cannot be clearly assigned to one of those owners, the contract is still too fuzzy.

---

## Target State Model

Phase 01 should introduce a dedicated membership-state enum separate from `NodeStatus`.

Suggested membership states:

- `Provisioned`
- `Joining`
- `Active`
- `Draining`
- `Stopped`
- `Faulted`
- `Removed`

Suggested runtime-health states should continue to use the engine's typed runtime vocabulary such as `Created`, `Starting`, `Running`, `Stopping`, and `Stopped`.

The important rule is this:

- **Membership state answers whether the cluster currently recognizes this node as a member.**
- **Runtime status answers what the local node process is doing right now.**

Those are related, but they are not interchangeable.

---

## Transition Authority Matrix

| Transition | Trigger | Authority | Writes required | Notes |
| --- | --- | --- | --- | --- |
| `Provisioned -> Joining` | Node start or explicit registration request | Config/bootstrap begins, controller accepts | Metadata creates membership record with new incarnation | This is where stale-incarnation fencing should begin. |
| `Joining -> Active` | Controller accepts node and first valid heartbeat path is established | Controller metadata | Membership state update, accepted endpoint, heartbeat baseline | This should not be inferred from operator registry probes. |
| `Active -> Draining` | Explicit operator/admin drain request | Controller metadata | Membership state update and rebalance intent | Drain should be first-class, not a side effect of stop. |
| `Draining -> Stopped` | Handoff complete and node stops | Controller metadata with runtime cooperation | Final assignment release and state update | Keeps rolling operations explicit. |
| `Active -> Faulted` | Heartbeat timeout or hard failure evidence | Controller metadata | Membership state update and failover workflow | Faulted should be distinct from removed. |
| `Faulted -> Joining` | Restart with accepted replacement incarnation | Controller metadata | New incarnation and rejoin flow | Prevent older instances from reclaiming the slot. |
| `Stopped -> Joining` | Clean restart | Controller metadata | New or reused incarnation depending on policy | Policy should be explicit, not accidental. |
| `Any -> Removed` | Explicit operator removal or durable cleanup decision | Controller metadata | Membership record removal and projection cleanup | Removal should be an authority decision, not a probe side effect. |

---

## Concrete Implications For Current Files

- [NodeSpec.cs](../../Engine/NodeSpec.cs) should become a typed bootstrap and admin intent model, not the definition of live membership.
- [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) should become explicitly projection-oriented.
- [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs) should hold canonical persisted node configuration, not derived runtime health.
- [EngineModels.cs](../../Engine/EngineModels.cs) should evolve `NodeRegistration` toward the authoritative membership record.
- [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs) should keep runtime-local status and health, while membership authority remains outside the node instance.
- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) should orchestrate ownership transitions instead of mutating every representation independently.

---

## Phase 01 Review Gate

Before starting code changes, each touched field or property should pass this test:

1. Is it part of static config, membership authority, runtime health, or operator projection?
2. Is there exactly one owner for updates to that field?
3. Is the type aligned with the engine's typed runtime model where one already exists?
4. Can a probe failure or stale restart accidentally mutate that field today?

If the answer to the last question is yes, the Phase 01 design is not sharp enough yet.
