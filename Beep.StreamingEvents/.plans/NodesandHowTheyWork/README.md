# Nodes and How They Work

**Date**: 2026-04-08  
**Scope**: Node model, cluster roles, controller ownership, membership, failover, replication, consumer coordination, and operational standards alignment

---

## Why this folder exists

This plan set documents how nodes currently work in Beep.StreamingEvents and how close that model is to the standards used by Kafka, RabbitMQ, Pulsar, NATS JetStream, and other production-grade broker systems.

The short version is:

- The project is structurally closer to Kafka than RabbitMQ because it already thinks in terms of nodes, leaders, partitions, replicas, heartbeats, and consumer groups.
- The current node abstraction is still lightweight: a node is mostly a runtime wrapper around the coordinator, while cluster authority lives in an in-memory metadata/controller layer.
- The biggest standards gap is not naming or public API shape. It is the lack of a durable, quorum-backed cluster metadata plane.

---

## Document Map

1. [Phase-00-Current-Node-Model-And-Standards-Review.md](Phase-00-Current-Node-Model-And-Standards-Review.md)
   - Baseline investigation of how nodes work today.
   - Direct comparison with Kafka-like and RabbitMQ-like standards.

2. [Standards-Comparison-Matrix.md](Standards-Comparison-Matrix.md)
   - Side-by-side comparison of Beep against Kafka, RabbitMQ, Pulsar, and NATS JetStream.

3. [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md)
   - File-by-file mapping of Beep node and cluster responsibilities to the closest subsystem in Kafka, RabbitMQ, Pulsar, and NATS JetStream.
   - Use this to decide where partial-class splits and authority boundaries should exist before code changes.

4. [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md)
   - Canonical node field ownership, state categories, and transition authority for join, drain, restart, and failure.
   - Use this to decide which fields belong to config, controller metadata, runtime health, or operator projection.

5. [Node-Lifecycle-Sequences-And-Write-Paths.md](Node-Lifecycle-Sequences-And-Write-Paths.md)
   - Current and target write paths for admin registration, runtime join, heartbeat refresh, failure handling, graceful removal, and probe updates.
   - Use this to decide which subsystem is allowed to mutate state during each lifecycle transition.

6. [Target-Partial-Class-And-Contract-Split-Map.md](Target-Partial-Class-And-Contract-Split-Map.md)
   - Exact file-level split targets for `NodeAdminManager`, small node contracts, and the `INodeRepository` narrowing path.
   - Use this immediately before the first Phase 01 structural refactor.

7. [Phase-01-Node-Identity-And-Membership-Plan.md](Phase-01-Node-Identity-And-Membership-Plan.md)
   - Canonical node identity, role model, join flow, registration, liveness ownership, and concrete code-change tasks.

8. [Phase-02-Controller-And-Metadata-Authority-Plan.md](Phase-02-Controller-And-Metadata-Authority-Plan.md)
   - Durable metadata, controller quorum, term fencing, and replay/snapshot behavior.

9. [Phase-03-Replication-And-Routing-Semantics-Plan.md](Phase-03-Replication-And-Routing-Semantics-Plan.md)
   - Leader/replica correctness, ISR durability, failover safety, and routing semantics.

10. [Phase-04-Consumer-Coordination-And-Operability-Plan.md](Phase-04-Consumer-Coordination-And-Operability-Plan.md)
   - Consumer-group durability, offset correctness, rolling operations, and operator workflows.

11. [todo.tracker.md](todo.tracker.md)
   - Execution tracker for the whole node standards-alignment program.

---

## Recommended Order

1. Read the baseline review first.
2. Read the standards matrix next.
3. Read the file-responsibility subsystem matrix before touching code.
4. Read the canonical node contract and state ownership document before Phase 01 refactors.
5. Read the lifecycle sequence and write-path document before changing join, drain, remove, or failover code.
6. Read the partial-class and contract split map before the first structural refactor in `Engine/`.
7. Execute Phase 01 before Phase 02.
8. Execute Phase 02 before Phase 03.
9. Execute Phase 03 before Phase 04.

That order matters because the current architecture needs a stable node membership contract before it can safely introduce durable controller state, and it needs durable controller state before replication and consumer ownership can be hardened to production standards.

---

## Implementation Standards

These standards apply to follow-on code work produced from this plan set:

- Use clean-code decomposition by concern. Large types should not keep lifecycle, health, persistence, discovery, mapping, and query logic in one file.
- Prefer typed models over stringly-typed runtime contracts where the engine already has strong enums or structured state.
- Use partial classes when one class remains conceptually cohesive but has several concern slices.
- Follow the existing partial-class precedent already used by [EventStreamingCoordinator.cs](../../Coordinator/EventStreamingCoordinator.cs) and its related partial files.
- Do not use partial classes to hide unrelated responsibilities. Each partial file should still map to one reason to change.
- Prefer async-first flows in admin and repository code. Avoid growing sync-over-async seams unless a compatibility layer is explicitly required.
- Use [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md) as the pre-refactor boundary map. If one file maps to several broker-style subsystems, split by concern before adding more behavior.

---

## Primary Source Files

- [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs)
- [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs)
- [ClusterController.cs](../../Engine/ClusterController.cs)
- [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs)
- [ConsumerGroupCoordinator.cs](../../Engine/ConsumerGroupCoordinator.cs)
- [PartitionAssigner.cs](../../Engine/PartitionAssigner.cs)
- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)
- [INodeRegistry.cs](../../Engine/INodeRegistry.cs)
- [INodeRepository.cs](../../Engine/INodeRepository.cs)
- [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs)
- [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs)
- [NodeSpec.cs](../../Engine/NodeSpec.cs)
- [EventStreamingCoordinator.cs](../../Coordinator/EventStreamingCoordinator.cs)
- [BeepStreaming.cs](../../BeepStreaming.cs)
- [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs)

---

## Executive Summary

If the goal is to make node behavior feel standard to operators who know Kafka, RabbitMQ, Redpanda, NATS JetStream, or Pulsar, the program should optimize for these outcomes:

- Nodes have one canonical identity and one canonical membership record.
- The controller/metadata plane survives restarts and supports safe leader transitions.
- Replica and ISR state survive failover and do not rely on optimistic in-memory repair.
- Consumer-group ownership and offset state are durable and predictable across broker failure.
- Rolling node operations become explicit first-class workflows instead of side effects of start/stop.

That is the intent of the phase plan in this folder.