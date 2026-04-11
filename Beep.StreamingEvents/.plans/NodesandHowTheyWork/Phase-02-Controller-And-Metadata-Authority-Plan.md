# Phase 02: Controller and Metadata Authority Plan

**Date**: 2026-04-08  
**Scope**: Durable cluster metadata, controller leadership, terms, quorum, replay, and safe topology mutation

---

## Goal

Turn the current controller/metadata layer into an authoritative control plane that can survive restart, failover, and rolling operations.

This is the most important standards-alignment phase in the program.

---

## Why this phase is critical

[ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs) is currently explicit about the core limitation:

- topology is in memory
- restart loses authority state
- recovery depends on startup config and live re-registration

That is the main reason the current cluster is not yet comparable to Kafka KRaft, RabbitMQ quorum-backed metadata behavior, Redpanda, Pulsar, or NATS JetStream control planes.

---

## Current Gaps

1. No durable metadata repository.
   - Nodes, topics, assignments, and group-coordinator ownership are not persisted as cluster authority state.

2. No controller term fencing beyond the leader-election abstraction.
   - The controller can be active or standby, but there is no durable metadata term or commit index.

3. No quorum-backed controller authority.
   - The current controller model is one active leader plus TTL renewal.

4. No metadata replay or snapshot recovery path.
   - A restart cannot rebuild control state from an authoritative log.

5. Topology mutations are in-memory first.
   - Topic creation, partition reassignment, and node failover update memory directly.

---

## Phase 02 Work

- [ ] Introduce `IClusterMetadataRepository`.
  - Persist nodes, topics, partition assignments, controller term, and coordinator ownership.
  - Support snapshot load on startup.

- [ ] Add a metadata write-ahead log.
  - Register node, deregister node, create topic, delete topic, assign partition, reassign group, and change controller term should all be durable mutations.

- [ ] Add controller term and metadata revision fencing.
  - Mutations must carry the active controller term.
  - Stale leaders must be rejected.

- [ ] Decide the target control-plane standard.
  - Preferred direction: Kafka KRaft style durable controller quorum.
  - Acceptable intermediate step: single durable controller with durable metadata repository and strict term fencing.

- [ ] Make startup replay deterministic.
  - Cluster restart should restore metadata from snapshots and/or log replay before nodes rejoin.

- [ ] Separate metadata health from broker health.
  - Controller availability, metadata durability, and broker liveness should not all collapse into one status flag.

---

## Suggested Design Direction

This phase should follow a **Kafka KRaft-inspired model**, not a RabbitMQ-style operator-centric one.

That means:

- durable metadata journal
- term-based controller leadership
- committed metadata revisions
- replay and snapshot recovery
- explicit mutation ordering

RabbitMQ remains useful as a reference for durable clustered state and quorum behavior, but the existing Beep architecture is already partition/controller oriented, so Kafka is the better target standard.

---

## Primary Files

- [ClusterController.cs](../../Engine/ClusterController.cs)
- [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs)
- [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs)
- [PartitionAssigner.cs](../../Engine/PartitionAssigner.cs)
- [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs)

---

## Exit Criteria

- Controller-critical metadata survives restart.
- Every topology mutation is durable before it becomes authoritative.
- Controller terms fence stale leaders.
- Cluster startup can replay metadata into a consistent control-plane snapshot.
- The control plane can be described as durable and authoritative rather than optimistic and in-memory.