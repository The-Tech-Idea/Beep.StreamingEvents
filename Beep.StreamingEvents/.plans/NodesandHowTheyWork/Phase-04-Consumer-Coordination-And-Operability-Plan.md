# Phase 04: Consumer Coordination and Operability Plan

**Date**: 2026-04-08  
**Scope**: Consumer-group durability, offset correctness, rolling operations, admin workflows, observability, and operator standards

---

## Goal

Make node behavior operationally predictable for both clients and operators.

By the time this phase starts, the project should already have a durable node membership model and a durable metadata/controller plane. This phase then focuses on the workflows users actually feel during maintenance, failover, and restart.

---

## Current Gaps

1. Consumer-group coordinator ownership is cluster state, but not yet clearly durable authority.
2. Offset durability is pluggable, but not yet presented as a broker-standard replicated internal mechanism.
3. Rolling restart and drain workflows are not yet first-class node operations.
4. Admin and runtime diagnostics are split across registry, health, and cluster surfaces.
5. Operator-facing standards are not yet documented as clearly as Kafka/RabbitMQ style runbooks.

---

## Phase 04 Work

- [ ] Make group coordinator ownership durable and restart-safe.
- [ ] Define the target offset durability contract.
  - Preferred direction: Kafka-like internal replicated offset authority.
  - Intermediate direction: strongly durable offset store with explicit recovery semantics.

- [ ] Add drain mode and rolling-restart workflows.
  - `Draining` should be a first-class node state, not just a stop precursor.
  - Consumers and partition leadership should migrate intentionally.

- [ ] Unify node diagnostics.
  - Membership state, runtime health, controller health, partition leadership, and replica lag should be queryable from one coherent admin surface.

- [ ] Add node-operations runbooks.
  - Join node
  - drain node
  - restart node
  - remove node
  - recover controller
  - recover broker with stale state

- [ ] Add chaos and regression coverage for the node contract.
  - Rolling restart
  - controller loss
  - broker loss during replication
  - consumer-group failover
  - offset recovery after restart

---

## Suggested Design Direction

This phase should optimize for the operator experience associated with Kafka-like systems:

- predictable rebalance windows
- visible node states
- explicit drain and recovery steps
- durable consumer position
- clear separation between cluster health and node health

RabbitMQ-style operator ergonomics are still worth borrowing for diagnostics and maintenance workflows, but the behavioral contract should stay aligned with the partitioned-broker model already present in the codebase.

---

## Primary Files

- [ConsumerGroupCoordinator.cs](../../Engine/ConsumerGroupCoordinator.cs)
- [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs)
- [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs)
- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)
- [NodeInfoServer.cs](../../Engine/NodeInfoServer.cs)
- [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs)
- [BeepStreamingWatchdog.cs](../../Engine/BeepStreamingWatchdog.cs)

---

## Exit Criteria

- Group coordination and offsets survive restart/failover predictably.
- Drain and rolling restart workflows are documented and supported.
- Operator diagnostics describe membership, health, leadership, and lag coherently.
- The node model can be explained to an experienced Kafka or RabbitMQ operator without caveats about basic lifecycle ambiguity.