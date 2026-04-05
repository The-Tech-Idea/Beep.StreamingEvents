---
help_file: architecture-boundaries.html
---

# Beep Streaming - Architecture Boundaries

## Purpose

This guide defines ownership boundaries between the four top-level orchestration types:

- `BeepStreamingCluster`
- `ClusterController`
- `BeepStreamingNode`
- `EventStreamingCoordinator`

Use this document before adding new orchestration, routing, metadata, subscription, or admin behavior.
If a change crosses one of these boundaries, introduce an explicit seam instead of letting responsibilities blur.

## Ownership Model

| Concern | Plane | Primary owner | Notes |
|---------|-------|---------------|-------|
| Cluster startup and shutdown | Platform composition | `BeepStreamingCluster` | Creates and stops controller, nodes, replication, router, watchdog |
| Node creation and wiring | Platform composition | `BeepStreamingCluster` | Owns the coordinator factory and node host creation |
| Controller leadership | Control plane | `ClusterController` | Election, renewal, standby watching |
| Metadata mutation | Control plane | `ClusterController` | Node registration, heartbeats, topic metadata, assignments |
| Rebalance and failover decisions | Control plane | `ClusterController` | Computes and commits assignment changes |
| Partition assignment mirror on a node | Node host | `BeepStreamingNode` | Local copy only, not authoritative cluster state |
| Node lifecycle and status | Node host | `BeepStreamingNode` | Wraps coordinator lifecycle and host identity |
| Publish and consume execution | Data plane | `EventStreamingCoordinator` | Serializer, broker adapter, retries, handler flow |
| Interceptors, idempotency, DLQ, outbox | Data plane | `EventStreamingCoordinator` | Runtime message-processing concerns |
| Local topic descriptors and broker-admin seam | Data plane | `EventStreamingCoordinator` plus `StreamBrokerAdminOperations` | Local runtime registration stays on the coordinator; broker-admin delegation is exposed through the narrower `IBrokerAdminClient` seam |
| Cross-node publish and consume entry points | Platform composition | `BeepStreamingCluster` | Cluster-level convenience surface delegates to node coordinators |

## Canonical State Ownership Matrix

When similar data appears in multiple layers, only one layer is authoritative. Everything else is a cache, mirror, or convenience read model.

| State slice | Canonical owner | Write path | Projections and readers | Boundary rule |
|---------|-------|---------------|-------|-------|
| Cluster topology and metadata versioning | `ClusterMetadataStore` in the engine control plane | `ClusterController` writes node, topic, and partition metadata; `BeepStreamingCluster` no-controller fallback mutates the same store; `ClusterMetadataStore.GetOrAssignGroupCoordinator(...)` now owns first-write group coordinator selection | `BeepStreamingCluster.Metadata` and `GetMetadata()`, router lookups, replication, watchdog, and admin cluster summaries | Treat `ClusterMetadataStore` as the single cluster-state authority. Reduce extra writers over time instead of creating parallel state holders. |
| Consumer-group membership, generation, and member assignment | `ConsumerGroupCoordinator` | `JoinGroupAsync`, `LeaveGroupAsync`, `HeartbeatAsync`, and the internal rebalance path mutate the group dictionaries | `ClusterRouter.ConsumeGroupAsync`, `BeepStreamingCluster.GetAllConsumerGroups()`, and broker-admin describe flows read or aggregate this state | Consumer-group runtime state is engine-owned. The coordinator facade does not own group membership or generation. |
| Committed consumer offsets | Durable `IConsumerOffsetStore` when configured, with `ConsumerGroupCoordinator` as the hot runtime cache | `ConsumerGroupCoordinator.CommitOffsetAsync(...)` updates `group.CommittedOffsets` and then calls `_offsetStore.CommitOffsetAsync(...)`; `StorageBackedOffsetStore` forwards to `IStreamStorageProvider` | `FetchCommittedOffsetAsync(...)`, admin lag queries, broker-admin offset reads, and local `GetGroupOffsets(...)` | Restart-safe authority lives behind `IConsumerOffsetStore`. The in-memory dictionary is a runtime cache and must not become a second durable source of truth. |
| Partition placement and group-coordinator routing | `ClusterMetadataStore` | `ClusterController.TriggerRebalanceAsync(...)`, `HandleNodeFailureAsync(...)`, and topic creation write assignments; `ClusterRouter` lazily assigns a coordinator node for groups | `BeepStreamingNode.AssignedPartitions`, router leader lookups, replication wiring, and cluster convenience routing | Node-level assigned partition lists are mirrors only. Cross-node placement questions must resolve through metadata. |
| Non-consumer-group runtime leases | `StreamRuntimeSubscriptionCoordinator` plus the subscription managers it fronts | `AcquireExclusive`, `AcquireShared`, `AcquireFailover`, and `AcquireKeyShared` create `RuntimeSubscriptionLease` instances and register active consumers | `StreamConsumerRuntime` uses the lease token for consume loops; disconnect paths dispose leases | This state is coordinator-local runtime state. Keep it separate from engine consumer-group coordination and controller leadership. |
| Node liveness and cluster health | `ClusterMetadataStore` for heartbeat/status plus `BeepStreamingWatchdog` for liveness transitions and cached health snapshots | `ClusterController.HeartbeatAsync(...)` updates heartbeats; watchdog transitions node status and triggers failover callbacks | `StreamingAdminService.GetNodeHealthAsync(...)`, `BeepStreamingNode.GetHealth()`, and `BeepStreamingCluster.GetHealth()` expose different projections | Distinguish authoritative cluster liveness from node-host uptime and topic-count snapshots. They are related but not interchangeable. |
| Topic and SLO runtime health | `EventStreamingCoordinator` | Local topic registration, SLO profile registration, and `StreamHealthEvaluator` over the coordinator metric hooks | Admin runtime read models, web health checks, and local coordinator callers | This is data-plane health only. Do not treat `EventStreamingCoordinator.GetHealth(...)` as node or cluster liveness. |

### Interpretation Notes

- Controller leadership is separate from cluster metadata and is owned by `ClusterController` through `ILeaderElection` plus `IsActiveController`.
- `EventStreamingCoordinator._topics` and `_sloProfiles` are local runtime catalog state, not cluster topology metadata.
- `BeepStreamingCluster.GetHealth()` aggregates node-host snapshots, while watchdog-backed admin health reads come from `BeepStreamingWatchdog.GetAllHealth()`.

## Type Boundaries

### BeepStreamingCluster

Owns:

- cluster lifecycle
- node composition and startup ordering
- replication, replica fetchers, group-coordinator wiring, watchdog wiring, and cluster router construction
- cluster-wide convenience APIs that route to the correct node

Does not own:

- per-message execution semantics
- serializer or interceptor behavior
- the authoritative rules for metadata mutation when a controller is active

Placement rule:

- If the change composes multiple nodes or services, it belongs here.

### ClusterController

Owns:

- control-plane leadership
- metadata writes
- node registration, deregistration, and heartbeat processing
- topic creation and deletion in cluster metadata
- rebalance and failover state transitions

Does not own:

- publish/consume loops
- handler execution or retry behavior
- node-local runtime state beyond metadata decisions

Placement rule:

- If the change mutates `ClusterMetadata` or affects partition/group placement, it belongs here.

### BeepStreamingNode

Owns:

- node identity, role, and lifecycle status
- local partition assignment mirrors applied by the cluster/controller
- hosting a single `EventStreamingCoordinator`

Does not own:

- cluster metadata authority
- rebalance decisions
- message-processing policy

Placement rule:

- If the change is purely about hosting one runtime instance, it belongs here.

### EventStreamingCoordinator

Owns:

- data-plane publish and consume behavior
- local subscription execution and broker request shaping
- serializer, schema checks, interceptors, retry, idempotency, DLQ, outbox, and local health/telemetry surfaces
- local runtime topic registration

Does not own:

- controller election
- cluster-wide metadata mutation
- partition assignment policy
- cluster topology decisions

Placement rule:

- If the change affects the local message path or broker interaction, it belongs here or in a lower-level data-plane service.

## Current Overlap Hotspots

These are the main places where the current code still crosses boundaries:

1. `BeepStreamingCluster` still contains manual rebalance and failover fallback logic when no controller is active.
2. `BeepStreamingCluster` exposes cluster-level publish and consume methods that directly route to node coordinators.
3. `EventStreamingCoordinator` still contains subscription surfaces, while broker-admin compatibility now routes through `StreamBrokerAdminOperations` and the narrower `IBrokerAdminClient` seam.
4. `BeepStreamingNode` exposes the coordinator directly for engine composition, which is acceptable only while the node stays thin.
5. Committed offsets currently exist as both `ConsumerGroupCoordinator` hot state and optional durable store state, so restart and admin behavior must follow the durable store rather than the in-memory dictionary.
6. Health is exposed through watchdog caches, node-host snapshots, cluster aggregates, and coordinator SLO reports. Those surfaces answer different questions and should not be merged casually.

## Boundary Rules For New Changes

1. If the feature changes cluster topology, node placement, or metadata versioning, put it in the control plane.
2. If the feature changes local delivery semantics, retry, serialization, or subscription execution, put it in the data plane.
3. If the feature only starts, stops, or tracks one runtime host, put it in the node host.
4. If the feature exists only to compose multiple services together, put it in the cluster layer.
5. If a feature needs information from another plane, prefer an interface or DTO seam over direct access to concrete internals.

## Recommended Refactor Sequence

1. Keep subscription logic moving behind coordinator-facing abstractions until runtime and admin paths use the same seam.
2. Reduce or isolate the cluster's no-controller fallback paths so control-plane behavior has one clear owner.
3. Move any cluster-wide admin operations out of the coordinator if they mutate topology or metadata.
4. Keep `BeepStreamingNode` limited to host concerns and avoid adding business logic there.

## Related Files

- `Beep.StreamingEvents/Engine/BeepStreamingCluster.cs`
- `Beep.StreamingEvents/Engine/ClusterController.cs`
- `Beep.StreamingEvents/Engine/BeepStreamingNode.cs`
- `Beep.StreamingEvents/Coordinator/EventStreamingCoordinator.cs`
- `Beep.StreamingEvents/.plans/revision2/03-cluster-coordinator-responsibility-overlap.md`