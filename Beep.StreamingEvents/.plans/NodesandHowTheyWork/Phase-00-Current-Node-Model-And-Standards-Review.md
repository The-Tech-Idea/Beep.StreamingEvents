# Phase 00: Current Node Model and Standards Review

**Date**: 2026-04-08  
**Scope**: Current node architecture and standards comparison against Kafka, RabbitMQ, Pulsar, NATS JetStream, and similar broker systems

---

## Goal

Establish a verified baseline for how nodes work today before any architecture changes are planned.

This phase is intentionally diagnostic. It answers two questions:

1. What does a node actually own in the current implementation?
2. Which parts already follow mainstream broker standards, and which parts are still simplified or non-durable?

---

## Verified Findings

1. A node is a thin runtime wrapper, not the full cluster authority.
   - [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs) adds identity, role, lifecycle state, and partition-assignment tracking around the coordinator.

2. The cluster layer, not the node, owns topology and orchestration.
   - [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) creates nodes, starts the cluster, runs rebalances, handles failure, and wires replication and consumer-group coordinators.

3. The controller is a single active leader with TTL-based renewal.
   - [ClusterController.cs](../../Engine/ClusterController.cs) elects a controller through `ILeaderElection`, renews leadership every 10 seconds, and uses a 30-second leadership TTL.

4. Cluster metadata is purely in memory today.
   - [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs) explicitly documents that topology is lost on restart and recommends a future persistent metadata repository.

5. Partition assignment is already Kafka-shaped.
   - [PartitionAssigner.cs](../../Engine/PartitionAssigner.cs) uses partition leaders, replica sets, ISR lists, and strategies such as RoundRobin, Range, Sticky, and CooperativeSticky.

6. Consumer-group coordination is also Kafka-shaped.
   - [ConsumerGroupCoordinator.cs](../../Engine/ConsumerGroupCoordinator.cs) tracks members, generations, heartbeats, committed offsets, and rebalance state.

7. The operator-facing node registry is separate from cluster metadata.
   - [INodeRegistry.cs](../../Engine/INodeRegistry.cs), [INodeRepository.cs](../../Engine/INodeRepository.cs), [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs), and [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs) manage remote-node registration and probing through HTTP/admin flows.

8. The public role/config model already thinks in terms of controllers and brokers.
   - [BeepStreaming.cs](../../BeepStreaming.cs) creates in-memory clusters with one `ControllerBroker` and the remaining nodes as `Broker`.
   - [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs) and [NodeSpec.cs](../../Engine/NodeSpec.cs) expose cluster seeds, replication factor, node role, heartbeat intervals, and rebalance timeouts.

---

## Standards Comparison

For the sharper side-by-side comparison requested for this plan set, see [Standards-Comparison-Matrix.md](Standards-Comparison-Matrix.md).

For the concrete file-to-subsystem ownership map that should guide refactors before code changes, see [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md).

For the field-level ownership and transition contract that sharpens Phase 01, see [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md).

## Where the current design already matches mainstream broker patterns

- **Kafka / Redpanda / Pulsar style partition model**
  - Leaders, replicas, ISR lists, partition routing, and rebalance strategies already exist.

- **Kafka style consumer-group model**
  - Group generations, leader election within the group, heartbeats, and assignment strategies are present.

- **Broker/controller split in principle**
  - The existence of `ControllerBroker` and `Broker` roles is directionally correct.

- **Health and failover loops**
  - Node liveness, heartbeat monitoring, and reassignment behavior are present even if simplified.

## Where the design is still below production-grade broker standards

- **Metadata durability**
  - Kafka KRaft and RabbitMQ metadata layers persist authoritative cluster state.
  - Beep currently keeps authoritative cluster metadata in memory only.

- **Controller quorum**
  - Kafka KRaft, RabbitMQ quorum queues, and other mature systems avoid single in-memory controller ownership.
  - Beep currently has one active controller with TTL-based failover.

- **Membership authority**
  - Mature systems have one canonical membership plane.
  - Beep currently splits remote-node registry/admin records from live cluster metadata.

- **Recovery semantics**
  - Mature systems replay logs or snapshots on restart.
  - Beep currently reconstructs state from config and live re-registration.

- **Rolling operations**
  - Mature systems support controlled drain, preferred leader handoff, and explicit rolling restart semantics.
  - Beep currently relies on rebalance/failover side effects.

---

## Architectural Reading

Beep.StreamingEvents is **closer to Kafka than RabbitMQ** in its internal mental model.

That is because the codebase is already centered on:

- topics and partitions
- leader and replica roles
- ISR membership
- partition assignment strategies
- consumer groups and heartbeats
- controller-managed failover

It is **not yet Kafka-grade** because the most critical Kafka-like guarantees are still missing:

- durable metadata log
- quorum-backed controller plane
- durable ISR and leader epoch management
- clearly fenced failover and restart semantics

It is **not RabbitMQ-like** in the classic sense because it does not treat the queue as the primary control abstraction, and it does not currently resemble RabbitMQ’s symmetric clustered metadata model plus quorum-queue Raft behavior.

---

## Problem Statement

The current node model is structurally promising but not yet standard enough for operators who expect mainstream broker behavior.

The main issue is not that nodes are missing labels or APIs. The issue is that cluster-critical authority still depends on optimistic in-memory state.

Until that changes, the system will keep looking like a capable cluster simulation rather than a production-grade broker control plane.

---

## Phase 00 Deliverables

- [x] Document current node responsibilities.
- [x] Document cluster/controller ownership boundaries.
- [x] Map the implementation to Kafka-like and RabbitMQ-like patterns.
- [x] Add a side-by-side matrix against Kafka, RabbitMQ, Pulsar, and NATS JetStream.
- [x] Add a file-by-file responsibility matrix that maps Beep files to the closest subsystem in Kafka, RabbitMQ, Pulsar, and NATS JetStream.
- [x] Identify the most important standards gaps.
- [x] Define the execution order for follow-on phases.

---

## Follow-on Phases

1. [Phase-01-Node-Identity-And-Membership-Plan.md](Phase-01-Node-Identity-And-Membership-Plan.md)
2. [Phase-02-Controller-And-Metadata-Authority-Plan.md](Phase-02-Controller-And-Metadata-Authority-Plan.md)
3. [Phase-03-Replication-And-Routing-Semantics-Plan.md](Phase-03-Replication-And-Routing-Semantics-Plan.md)
4. [Phase-04-Consumer-Coordination-And-Operability-Plan.md](Phase-04-Consumer-Coordination-And-Operability-Plan.md)

---

## Exit Criteria

This baseline phase is complete when future work can use the same vocabulary consistently:

- node
- broker role
- controller role
- membership
- metadata authority
- partition leadership
- replica and ISR state
- consumer-group coordination
- operator registry vs live cluster state

That vocabulary is now established by the findings above.