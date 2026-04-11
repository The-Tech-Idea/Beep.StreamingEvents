# Phase 03: Replication and Routing Semantics Plan

**Date**: 2026-04-08  
**Scope**: Partition leadership, replica state, ISR durability, high-watermark correctness, failover safety, and routing behavior

---

## Goal

Harden the broker/data-plane behavior so partition leadership and failover semantics feel predictable to operators who know Kafka, Redpanda, or quorum-based broker systems.

---

## Why this phase matters

The current implementation already has the right vocabulary:

- leaders
- replicas
- ISR lists
- partition assigners
- cluster routing

That is a strong foundation. The gap is that too much of this state is still treated as immediately repairable runtime memory instead of durable correctness state.

---

## Current Gaps

1. Replica and ISR state are not yet clearly durable cluster authority.
2. Failover is optimistic.
   - Dead-node reassignment promotes replicas and rebuilds assignments quickly, but without durable leader epochs and strict fencing.
3. No preferred leader handoff or graceful partition drain.
4. No clearly documented min-ISR enforcement path for unsafe leader election scenarios.
5. Routing depends on current assignment state but not yet on durable partition epoch safety.

---

## Phase 03 Work

- [ ] Introduce partition epoch / leader epoch tracking.
  - Partition leadership changes should be versioned and fenced.

- [ ] Persist ISR transitions.
  - Joining and leaving ISR should not be volatile runtime-only behavior.

- [ ] Add min-ISR and unclean-election policy enforcement.
  - Match the kind of safety knobs operators expect from Kafka-like systems.

- [ ] Add graceful leader handoff.
  - A draining node should be able to transfer partition leadership intentionally instead of waiting for failure detection.

- [ ] Tighten replica catch-up and high-watermark semantics.
  - Replica progress and safe read/write boundaries should survive restart.

- [ ] Validate routing against durable authority.
  - [ClusterRouter.cs](../../Engine/ClusterRouter.cs) and partition ownership logic should trust durable controller state, not just transient assignments.

---

## Suggested Design Direction

Target **Kafka-like replication semantics** with explicit safety controls.

RabbitMQ quorum queues are useful as a reference for durable leadership transfer and quorum safety, but the current architecture already organizes data around partitions and brokers, so the best fit remains Kafka-style leader/ISR rules.

---

## Primary Files

- [PartitionAssigner.cs](../../Engine/PartitionAssigner.cs)
- [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs)
- [ClusterController.cs](../../Engine/ClusterController.cs)
- [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs)
- [ReplicationManager.cs](../../Engine/ReplicationManager.cs)
- [ReplicaFetcher.cs](../../Engine/ReplicaFetcher.cs)
- [ClusterRouter.cs](../../Engine/ClusterRouter.cs)

---

## Exit Criteria

- Leadership changes are fenced by durable partition epochs.
- ISR transitions are durable and auditable.
- Unsafe failover rules are explicit and configurable.
- Graceful leader handoff exists for rolling maintenance.
- Routing decisions rely on durable partition authority.