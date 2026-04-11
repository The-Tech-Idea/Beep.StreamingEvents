# Phase 01: Node Identity and Membership Plan

**Date**: 2026-04-08  
**Scope**: Canonical node identity, role model, membership records, join/leave flows, liveness ownership, and concrete code-change tasks for the current node, registry, and admin files

---

## Goal

Make node identity and membership authoritative, consistent, and easy to reason about.

This phase should answer a simple operator question with no ambiguity:

> What exactly is a node, where is its authoritative membership record, and how does it join, drain, restart, or leave the cluster?

---

## Why this phase comes first

The codebase currently has two overlapping node surfaces:

- a **live cluster metadata** surface in [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs)
- an **operator/admin registry** surface in [INodeRegistry.cs](../../Engine/INodeRegistry.cs), [INodeRepository.cs](../../Engine/INodeRepository.cs), and [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)

That split is workable for tooling, but it is not yet a clean membership standard.

Kafka-like systems treat broker registration as part of the cluster authority plane. RabbitMQ-like systems treat cluster membership as a first-class cluster concern, not just an operator convenience record.

For the file-by-file boundary map that should constrain refactors in this phase, see [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md).

For the concrete field ownership and transition authority contract that should shape the implementation, see [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md).

For the exact current and target mutation paths across config, metadata, runtime, and projection layers, see [Node-Lifecycle-Sequences-And-Write-Paths.md](Node-Lifecycle-Sequences-And-Write-Paths.md).

For the exact file-level split targets that should be used before the first structural refactor, see [Target-Partial-Class-And-Contract-Split-Map.md](Target-Partial-Class-And-Contract-Split-Map.md).

---

## Current Gaps

1. Node identity exists in multiple forms.
   - `NodeId` lives in config, node runtime, admin DTOs, registry entries, and cluster metadata.

2. Role modeling is only partially canonical.
   - Runtime code uses `NodeRole`.
   - [NodeSpec.cs](../../Engine/NodeSpec.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), and [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs) still carry string roles.

3. Registration is not one canonical workflow.
   - Nodes can be created from config, added through cluster startup, or registered remotely through admin flows.

4. Liveness ownership is split.
   - Cluster heartbeats update live node state.
   - [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs) probes HTTP endpoints and patches operator-facing status separately.

5. There is no broker epoch or durable membership term.
   - Mature systems use node epochs, terms, or incarnation IDs to fence stale members.

6. The current file layout is still serviceable but not clean enough for the amount of behavior now being planned.
   - [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) mixes lifecycle, cluster operations, discovery, config I/O, query mapping, and static conversion helpers.
   - [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs) mixes lifecycle, health, and partition-assignment behavior in one file.
   - [JsonFileNodeRepository.cs](../../Engine/JsonFileNodeRepository.cs) and [FileBackedNodeRegistry.cs](../../Engine/FileBackedNodeRegistry.cs) each hold multiple concerns in a single file.

---

## Implementation Rules For This Phase

- Follow clean-code decomposition by concern.
- Prefer typed runtime models over stringly-typed role and state fields.
- Use partial classes for large cohesive types instead of letting one file become a control surface for unrelated behaviors.
- Follow the partial-class precedent already established by [EventStreamingCoordinator.cs](../../Coordinator/EventStreamingCoordinator.cs) and its related partial files.
- Treat [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs) and [BeepStreamConfigFile.Json.cs](../../BeepStreamConfigFile.Json.cs) as a second good precedent: one cohesive type, split by persistence and mapping concern.
- Keep each partial file tied to one reason to change.
- Use [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md) as the subsystem-boundary check before splitting any file. If a proposed split does not reduce subsystem mixing, it is probably the wrong split.
- Use [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md) as the field-ownership and transition-authority check before changing models or repository contracts.
- Use [Node-Lifecycle-Sequences-And-Write-Paths.md](Node-Lifecycle-Sequences-And-Write-Paths.md) as the mutation-path check before changing join, failover, drain, restart, or remove flows.
- Use [Target-Partial-Class-And-Contract-Split-Map.md](Target-Partial-Class-And-Contract-Split-Map.md) as the structural decomposition check before splitting `NodeAdminManager` or narrowing `INodeRepository`.

---

## Concrete Code-Change Tasks

The table below is implementation-oriented, but it should be read together with [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md). That matrix explains why each file is a split candidate or why it should stay thin and authoritative in only one boundary.

| File | Current issue | Planned change |
| --- | --- | --- |
| [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs) | One file mixes lifecycle, health, and partition assignment. No explicit membership epoch or drain state. | Split into partials such as `BeepStreamingNode.Lifecycle.cs`, `BeepStreamingNode.Health.cs`, and `BeepStreamingNode.Partitions.cs`. Add membership-state and incarnation fields or adapters needed by the new membership model. |
| [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) | One class mixes node lifecycle, cluster operations, discovery, config I/O, query mapping, and record conversion. | Split into partials such as `NodeAdminManager.Nodes.cs`, `NodeAdminManager.Cluster.cs`, `NodeAdminManager.Config.cs`, `NodeAdminManager.Discovery.cs`, and `NodeAdminManager.Mapping.cs`. Extract validation and mapping helpers so admin operations stay orchestration-focused. |
| [INodeRegistry.cs](../../Engine/INodeRegistry.cs) | Registry contract currently reads like both an operator registry and a live-membership store. | Narrow the contract so it is clearly a projection/cache surface, or introduce a separate membership authority contract and keep `INodeRegistry` operator-focused. |
| [INodeRepository.cs](../../Engine/INodeRepository.cs) | Repository persists registration and config, but has no canonical membership epoch/state contract. | Add APIs or a sibling contract for authoritative membership records, membership-state transitions, and incarnation fencing. |
| [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs) | Probe loop updates the same registry surface that operators also treat as a source of truth. | Limit this service to telemetry projection updates only. Do not let probe status define authoritative membership transitions. |
| [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) | Uses string role/status fields and lacks cluster identity, incarnation, and membership-state fields. | Recast it as an operator/runtime projection model, backed by typed role/state conversions and explicit projection-only fields. |
| [NodeSpec.cs](../../Engine/NodeSpec.cs) | Admin registration spec uses string role and does not model cluster identity or incarnation. | Align the spec with the canonical node contract and typed role model. |
| [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs) | Config record carries role as a string and does not express membership envelope fields. | Align persisted node config with the canonical node identity and cluster membership contract. |
| [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs) and [BeepStreamConfigFile.Json.cs](../../BeepStreamConfigFile.Json.cs) | Config parsing and config-record mapping are canonical, but node-membership fields still stop short of a full membership envelope. | Extend the canonical config model to carry the membership fields that must survive round-trip into node config records and runtime options. Keep the partial split by concern. |
| [BeepStreamHostConfiguration.cs](../../BeepStreamHostConfiguration.cs) | Host binding aliases currently cover node identity and role, but not a richer membership contract. | Expand host bindings only after the canonical membership fields are finalized so host overrides and JSON config round-trip through the same keys. |
| [BeepStreamingOptions.cs](../../BeepStreamingOptions.cs) and [BeepStreamRuntimeFactory.cs](../../BeepStreamRuntimeFactory.cs) | Single-node runtime bootstrap is the final typed handoff from config to node. | Keep role and future membership fields canonical through `ToStreamingOptions()` and `BeepStreamRuntimeFactory.Create(...)` so config values cannot be dropped during bootstrap. |
| [FileBackedNodeRegistry.cs](../../Engine/FileBackedNodeRegistry.cs) | Persistence, debounce-save logic, watcher logic, and merge logic are all in one file. | Split into partials such as `FileBackedNodeRegistry.Persistence.cs`, `FileBackedNodeRegistry.Watcher.cs`, and `FileBackedNodeRegistry.Merge.cs`. Keep it explicitly projection-oriented. |
| [JsonFileNodeRepository.cs](../../Engine/JsonFileNodeRepository.cs) | Registry delegation and config persistence live together in one file. | Split into partials such as `JsonFileNodeRepository.Registry.cs`, `JsonFileNodeRepository.Config.cs`, and `JsonFileNodeRepository.Lifecycle.cs`. Clarify the boundary between config persistence and registry projection. |

---

## Feature Work

- [ ] Define one canonical node identity contract.
  - Required fields: `NodeId`, `Role`, `Endpoint`, `ClusterId`, `Incarnation/Epoch`, `RegisteredAt`, and `MembershipState`.
  - The canonical contract should feed [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs), [NodeSpec.cs](../../Engine/NodeSpec.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), and [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs).
  - Use [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md) as the source document for which fields are authoritative, projected, or config-only.
  - Phase 01 checkpoint already landed: `ClusterId` now round-trips through [NodeSpec.cs](../../Engine/NodeSpec.cs), [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs), [BeepStreamConfigFile.Json.cs](../../BeepStreamConfigFile.Json.cs), and the projection registry path, while `AdvertisedEndpoint` now aliases the existing `Url` field on bootstrap/projection models.
  - Runtime checkpoint now landed too: [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs) exposes runtime `ClusterId`, [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs) pushes `cluster.id` into [BeepStreamingOptions.cs](../../BeepStreamingOptions.cs), and [NodeInfoServer.cs](../../Engine/NodeInfoServer.cs) plus [RemoteNodeClient.cs](../../Engine/RemoteNodeClient.cs) surface that identity on probe/discovery paths.

- [ ] Separate **operator registry** from **cluster membership authority** explicitly.
  - Keep remote-node admin discovery for UX.
  - Make it clear which store is authoritative for live cluster membership.
  - Current checkpoint: `StreamingAdminService` now exposes a distinct live-cluster lifecycle seam for restart and decommission, cluster HTTP routes/client methods use explicit `/live/*` node actions, the web cluster page decommissions live nodes through that seam, and registry/discovery cleanup still uses the older bootstrap/projection delete path.

- [x] Define a standard node lifecycle model.
  - Suggested membership states: `Provisioned`, `Joining`, `Active`, `Draining`, `Stopped`, `Faulted`, `Removed`.
  - Keep runtime health states distinct from membership states.
  - Follow the transition authority matrix in [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md) so drain, fault, and removal cannot be inferred from the wrong subsystem.
  - Checkpoint landed: [EngineModels.cs](../../Engine/EngineModels.cs) now defines `NodeMembershipState`, [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs) stores membership separately from runtime `NodeStatus`, [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) uses explicit `Draining`/`Stopped`/`Removed` transitions, and [BeepStreamingWatchdog.cs](../../Engine/BeepStreamingWatchdog.cs) now updates runtime health only.
  - Follow-up checkpoint landed: startup joins now route through [ClusterController.Membership.cs](../../Engine/ClusterController.Membership.cs) whenever a controller exists, and [BeepStreamingCluster.Heartbeats.cs](../../Engine/BeepStreamingCluster.Heartbeats.cs) keeps controller heartbeats incarnation-aware for every live runtime.

- [ ] Design a canonical join, drain, leave, and restart protocol.
  - Join should create or refresh a membership record.
  - Drain should be explicit and operator-visible.
  - Leave should support graceful cluster detachment.
  - Failure should transition through suspect/faulted semantics instead of skipping directly to topology mutation.
  - Use [Node-Lifecycle-Sequences-And-Write-Paths.md](Node-Lifecycle-Sequences-And-Write-Paths.md) to eliminate duplicate writes and to keep projection-only paths out of membership authority.
  - Current checkpoint: leader-side orphan joins now fail closed unless [NodeInfoServer.cs](../../Engine/NodeInfoServer.cs) is given a controller-backed acceptance handler, [BeepStreamingCluster.Joins.cs](../../Engine/BeepStreamingCluster.Joins.cs) creates live membership through the active controller, the console host wires that handler into the runtime `NodeInfoServer`, and accepted joins return `NodeJoinAcceptance` with the controller-assigned incarnation instead of treating the local registry as membership authority.
  - Follow-up checkpoint: [ClusterController.Lifecycle.cs](../../Engine/ClusterController.Lifecycle.cs) now owns drain/stop/remove transitions, [BeepStreamingCluster.NodeLifecycle.cs](../../Engine/BeepStreamingCluster.NodeLifecycle.cs) keeps graceful restart separate from permanent leave, and same-node restart now stops at `Stopped` so the next registration increments incarnation instead of recreating identity from scratch.
  - Latest checkpoint: whole-cluster shutdown now uses the same stop contract too. [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) routes `StopAsync(...)` through the existing node `Stopped` transition helper, so cluster-wide shutdown no longer bypasses controller-owned membership state.

- [x] Introduce node epoch or incarnation fencing.
  - Prevent stale restarts from claiming an older identity without explicit replacement semantics.
  - Checkpoint landed: [ClusterMetadataStore.Membership.cs](../../Engine/ClusterMetadataStore.Membership.cs) now auto-increments node incarnations on accepted re-registration and rejects stale registrations with older incarnations, while [ClusterController.Membership.cs](../../Engine/ClusterController.Membership.cs) activates membership using the accepted incarnation.
  - Follow-up checkpoint landed: `HeartbeatAsync(nodeId, incarnation)` is now the live controller path exercised by [BeepStreamingCluster.Heartbeats.cs](../../Engine/BeepStreamingCluster.Heartbeats.cs), and stale incarnation heartbeats are covered by regression tests.

- [ ] Align config/bootstrap with the membership model.
  - [BeepStreaming.cs](../../BeepStreaming.cs), [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs), and [NodeSpec.cs](../../Engine/NodeSpec.cs) should all describe the same node contract.

---

## Fix Work

- [ ] Remove string role drift where the engine already has `NodeRole`.
  - Start with [NodeSpec.cs](../../Engine/NodeSpec.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), and [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs).
  - Current checkpoint: typed-role compatibility views and canonical admin role normalization are already in place, but the public/admin surfaces are not fully migrated off string role inputs yet.

- [ ] Keep the config-to-runtime role handoff canonical.
  - [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs), [BeepStreamingOptions.cs](../../BeepStreamingOptions.cs), and [BeepStreamRuntimeFactory.cs](../../BeepStreamRuntimeFactory.cs) must preserve typed node role and future membership fields without silently falling back to defaults.

- [x] Stop probe status from behaving like membership truth.
  - [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs) should update projection health only.
  - Checkpoint landed: the runtime probe path now projects `MembershipState` and `Incarnation` through [NodeInfoServer.cs](../../Engine/NodeInfoServer.cs), [RemoteNodeClient.cs](../../Engine/RemoteNodeClient.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), and discovery surfaces, while membership authority remains in controller metadata.

- [ ] Eliminate mixed responsibilities from the admin layer.
  - [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) should orchestrate use cases, not own every mapper and every concern slice in one file.

- [ ] Reduce sync-over-async pressure in the admin query surface.
  - The current `GetAllNodes()` and `GetNode()` wrappers in [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) should not become the pattern for new work.

- [ ] Clarify projection vs authority naming.
  - `RemoteNodeInfo` should read as a projection model.
  - Membership authority models should be named separately.

---

## Enhancement Work

- [ ] Apply partial-class decomposition to the large cohesive types in this phase.
  - [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs)
  - [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)
  - [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs) and [BeepStreamConfigFile.Json.cs](../../BeepStreamConfigFile.Json.cs) should remain the model for cohesive partial splits in config work
  - [JsonFileNodeRepository.cs](../../Engine/JsonFileNodeRepository.cs)
  - [FileBackedNodeRegistry.cs](../../Engine/FileBackedNodeRegistry.cs)
  - Follow [Target-Partial-Class-And-Contract-Split-Map.md](Target-Partial-Class-And-Contract-Split-Map.md) for the first structural split so file names and concern boundaries stay consistent.

- [ ] Add focused tests for the new node contract.
  - join
  - restart with same node identity
  - stale incarnation rejection
  - drain transition
  - operator registry remaining non-authoritative during probe failure
  - Current checkpoint: focused regression coverage now includes stale-heartbeat rejection in [ClusterControllerReliabilityRegressionTest.cs](../../Tests/ExampleRegressions/ClusterControllerReliabilityRegressionTest.cs) and accepted-incarnation orphan join handling in [ConfigurationCentralizationRegressionTest.cs](../../Tests/ExampleRegressions/ConfigurationCentralizationRegressionTest.cs).
  - Follow-up checkpoint: [ConfigurationCentralizationRegressionTest.cs](../../Tests/ExampleRegressions/ConfigurationCentralizationRegressionTest.cs) now also covers same-node graceful restart with a higher incarnation, and the focused filter currently passes with 36 tests.
  - Latest checkpoint: [AdminNodeLifecycleRegressionTest.cs](../../Tests/ExampleRegressions/AdminNodeLifecycleRegressionTest.cs) now covers the live admin restart/decommission seam, and [ConfigurationCentralizationRegressionTest.cs](../../Tests/ExampleRegressions/ConfigurationCentralizationRegressionTest.cs) now covers whole-cluster stop transitioning live nodes to `Stopped`; execution of both remains blocked by unrelated `BeepDM/DataManagementEngineStandard` `DataBlockInfo` compile errors outside the Phase 01 changes.

- [ ] Add operator-facing documentation once the code changes exist.
  - explain the difference between node config, node registry projection, and authoritative cluster membership

- [ ] Use the file-to-subsystem matrix as a review gate before cutting code.
  - each touched file should either move closer to one subsystem boundary or remain intentionally thin as a translation/composition layer

---

## Suggested Design Direction

Use a **Kafka-like membership contract** rather than a RabbitMQ-like one.

That means:

- one canonical broker identity
- explicit broker registration
- controller-owned membership state
- epoch-based fencing for stale brokers
- clear separation between membership and health telemetry

Keep the current admin registry as an operator convenience layer, but stop allowing it to behave like a second source of truth.

---

## Primary Files

- [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs)
- [NodeSpec.cs](../../Engine/NodeSpec.cs)
- [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs)
- [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs)
- [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs)
- [BeepStreamConfigFile.Json.cs](../../BeepStreamConfigFile.Json.cs)
- [BeepStreamHostConfiguration.cs](../../BeepStreamHostConfiguration.cs)
- [BeepStreamingOptions.cs](../../BeepStreamingOptions.cs)
- [BeepStreamRuntimeFactory.cs](../../BeepStreamRuntimeFactory.cs)
- [INodeRegistry.cs](../../Engine/INodeRegistry.cs)
- [INodeRepository.cs](../../Engine/INodeRepository.cs)
- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)
- [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs)
- [FileBackedNodeRegistry.cs](../../Engine/FileBackedNodeRegistry.cs)
- [JsonFileNodeRepository.cs](../../Engine/JsonFileNodeRepository.cs)
- [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs)
- [NodeInfoServer.cs](../../Engine/NodeInfoServer.cs)

---

## Exit Criteria

- There is one canonical node identity model.
- Runtime and admin layers use the same role vocabulary.
- Join, drain, leave, restart, and failure are separate explicit transitions.
- Operator registry and live membership have documented non-overlapping responsibilities.
- Stale node restarts can be fenced by epoch/incarnation.
- The targeted node, registry, and admin types are split into clean concern-based files where partial classes are appropriate.