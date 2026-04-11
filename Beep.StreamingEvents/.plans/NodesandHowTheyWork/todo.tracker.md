# Node Standards Alignment Tracker

**Date created**: 2026-04-08  
**Program**: Nodes and how they work

---

## Planning Artifacts

- [x] Baseline node review created.
- [x] Standards comparison matrix created.
- [x] File-to-subsystem responsibility matrix created.
- [x] Canonical node contract and state ownership document created.
- [x] Lifecycle sequence and write-path document created.
- [x] Partial-class and contract split map created.
- [x] Phase plan documents created.
- [x] Execution order documented.

---

## Execution Tracker

## Phase 00: Baseline and standards review

- [x] Document current node responsibilities.
- [x] Document cluster/controller ownership boundaries.
- [x] Compare current design to Kafka-like and RabbitMQ-like patterns.
- [x] Identify the highest-risk standards gaps.

Document: [Phase-00-Current-Node-Model-And-Standards-Review.md](Phase-00-Current-Node-Model-And-Standards-Review.md)

## Phase 01: Node identity and membership

- [ ] Define one canonical node identity contract.
- [x] Define one canonical membership-state model.
- [ ] Unify role vocabulary across runtime, config, admin, and registry surfaces.
- [x] Split `BeepStreamingNode`, `NodeAdminManager`, `JsonFileNodeRepository`, and `FileBackedNodeRegistry` into clean concern-based partial files.
- [ ] Design a standard join, drain, leave, restart, and fence flow.
- [ ] Separate operator registry responsibilities from live cluster authority.
- [x] Add focused regression coverage for membership and incarnation behavior.

Implementation notes:
- Completed the first structural slice in code: `NodeAdminManager` was split into concern-based partial files.
- Completed the one-type-per-file contract cleanup for `NodeSpec.cs` by extracting `ClusterSpec` and `NodeAdminResult`.
- Narrowed `INodeRepository` behind `INodeProjectionStore`, `INodeConfigStore`, and `INodeProbeSettings`, while keeping compatibility constructors in the admin and sync-service entry points.
- Split `JsonFileNodeRepository` into root, lifecycle, registry/projection, and config partials.
- Split `FileBackedNodeRegistry` into root, registry delegation, persistence, watcher, and merge partials.
- Added a compatibility-first typed-role seam: `NodeSpec`, `RemoteNodeInfo`, and `NodeConfigRecord` now expose typed role views while the admin/config path canonicalizes string role writes and rejects unknown admin role values.
- Extended the canonical identity seam part-way: `cluster.id` now round-trips through `NodeSpec`, `NodeConfigRecord`, `BeepStreamConfigFile.Json.cs`, `RemoteNodeInfo`, and persisted registry projection, while node summaries now surface `ClusterId`.
- Added compatibility `AdvertisedEndpoint` aliases on the bootstrap/projection node models and focused regression tests covering cluster identity plus endpoint round-trip/admin registration persistence.
- Landed the first controller-owned membership seam: `NodeRegistration` now carries explicit `MembershipState`, `Incarnation`, and separate `RuntimeStatus`; `ClusterMetadataStore` exposes membership-aware helpers; `ClusterController` and `BeepStreamingCluster` now register, fault, drain, and remove nodes through that metadata model instead of overloading `NodeStatus` alone.
- Extended runtime/projection visibility for the new seam too: `BeepStreamingNode`, `NodeInfoServer`, `RemoteNodeClient`, discovery DTOs, and `RemoteNodeInfo` now project membership state plus incarnation, while the watchdog only mutates runtime health projection.
- Extended the runtime/probe identity seam too: `BeepStreamingOptions` now carries `ClusterId`, `BeepStreamingNode` exposes runtime `ClusterId`, `BeepStreamRuntimeFactory` and `BeepStreamingCluster` stamp it onto runtime nodes, and `NodeInfoServer`/`RemoteNodeClient`/discovery now propagate `ClusterId` through `/info` and probe-based discovery results.
- Tightened controller ownership on the live join path: `BeepStreamingCluster` now routes startup joins through `ClusterController` whenever one exists, and per-node heartbeat loops now send the accepted incarnation on every controller heartbeat.
- Tightened the leader orphan-join contract too: `NodeInfoServer` now requires a controller-backed join handler for `POST /admin/nodes`, `BeepStreamingCluster.AcceptOrphanJoinAsync(...)` creates the live membership record through the active controller, the console host wires that handler into the runtime server, and `RemoteNodeClient` can parse the resulting `NodeJoinAcceptance` payload with the accepted incarnation.
- Focused regression coverage for this checkpoint now includes stale-heartbeat fencing and accepted-incarnation orphan join responses; the current focused filter passes with 35 tests.
- Split graceful leave from restart semantics: `ClusterController` now owns drain/stop/remove transitions, `BeepStreamingCluster.RemoveNodeAsync(...)` uses those fenced transitions for permanent leave, and `BeepStreamingCluster.RestartNodeAsync(...)` now preserves the membership record through `Stopped` so same-node restart increments `Incarnation` instead of resetting identity.
- Updated the console operator path to consume the authoritative join result: `cluster add-child` now uses `RequestAddOrphanWithAcceptanceAsync(...)` and projects the accepted cluster ID, membership state, and incarnation instead of inventing a local `Joining` record.
- Focused regression coverage for this checkpoint now includes same-node graceful restart with higher incarnation; the current focused filter passes with 36 tests, while standalone library-only builds are still blocked by unrelated `BeepDM` `DataBlockInfo` compile errors.
- Exposed the live lifecycle seam through operator services too: `StreamingAdminService` now has explicit live-cluster restart/decommission methods backed by `StreamingAdminNodeLifecycleService`, the console host wires that seam when a `BeepStreamingCluster` exists, and cluster HTTP routes/client methods now distinguish live `/nodes/{nodeId}/live/*` actions from bootstrap/projection deletion.
- Aligned operator UX with the split: the CLI now has `cluster nodes restart`, CLI decommission uses the live admin seam, the web cluster page removes nodes through live decommission, and discovery/bootstrap cleanup still uses the older registry delete path.
- Focused lifecycle regression coverage now includes the admin seam (`AdminNodeLifecycleRegressionTest`), but execution of that new test is currently blocked by the unrelated `BeepDM/DataManagementEngineStandard` `DataBlockInfo` compile errors; editor diagnostics for all touched files are clean.
- Aligned whole-cluster shutdown with the same membership protocol: `BeepStreamingCluster.StopAsync(...)` now routes node shutdown through the `Stopped` transition helper instead of bypassing membership state, so runtime nodes and controller-owned metadata agree on `Stopped` during cluster shutdown.
- Added focused regression coverage for whole-cluster stop semantics in `ConfigurationCentralizationRegressionTest`, and confirmed the direct filtered `dotnet test` path is still blocked only by the same unrelated `BeepDM/DataManagementEngineStandard` `DataBlockInfo` compile errors.

Document: [Phase-01-Node-Identity-And-Membership-Plan.md](Phase-01-Node-Identity-And-Membership-Plan.md)

Comparison matrix: [Standards-Comparison-Matrix.md](Standards-Comparison-Matrix.md)

Boundary matrix: [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md)

Contract and ownership document: [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md)

Lifecycle sequence document: [Node-Lifecycle-Sequences-And-Write-Paths.md](Node-Lifecycle-Sequences-And-Write-Paths.md)

Partial-class and contract split map: [Target-Partial-Class-And-Contract-Split-Map.md](Target-Partial-Class-And-Contract-Split-Map.md)

## Phase 02: Controller and metadata authority

- [ ] Add a durable cluster metadata repository.
- [ ] Add metadata log and replay/snapshot support.
- [ ] Add controller term and mutation fencing.
- [ ] Decide quorum target and migration path.
- [ ] Make startup restore authoritative cluster state.

Document: [Phase-02-Controller-And-Metadata-Authority-Plan.md](Phase-02-Controller-And-Metadata-Authority-Plan.md)

## Phase 03: Replication and routing semantics

- [ ] Add partition and leader epochs.
- [ ] Persist ISR transitions.
- [ ] Enforce min-ISR and failover safety policy.
- [ ] Add graceful leader handoff and drain behavior.
- [ ] Align routing with durable assignment authority.

Document: [Phase-03-Replication-And-Routing-Semantics-Plan.md](Phase-03-Replication-And-Routing-Semantics-Plan.md)

## Phase 04: Consumer coordination and operability

- [ ] Make group coordinator ownership durable.
- [ ] Define durable offset authority semantics.
- [ ] Add rolling restart and drain workflows.
- [ ] Unify operator diagnostics for membership, health, and lag.
- [ ] Add node runbooks and failure regression coverage.

Document: [Phase-04-Consumer-Coordination-And-Operability-Plan.md](Phase-04-Consumer-Coordination-And-Operability-Plan.md)

---

## Priority Notes

- Phase 01 and Phase 02 are architectural prerequisites.
- Phase 03 should not start until controller and metadata authority are durable enough to fence stale leadership.
- Phase 04 should refine user and operator experience after the control plane is trustworthy.

---

## Definition of Done for the Whole Program

- Nodes have one canonical identity and membership model.
- Cluster authority survives restart.
- Leadership and ISR changes are durable and fenced.
- Consumer position and coordinator ownership are predictable after failure.
- Rolling operations are explicit supported workflows.
- The architecture can be explained as production-standard rather than best-effort/in-memory.