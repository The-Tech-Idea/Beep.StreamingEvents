# File Responsibility and Subsystem Mapping Matrix

**Date**: 2026-04-08  
**Scope**: File-by-file mapping of Beep node and cluster responsibilities to the closest equivalent subsystem in Kafka, RabbitMQ, Pulsar, and NATS JetStream

---

## Purpose

This matrix sharpens the planning set in a different way than [Standards-Comparison-Matrix.md](Standards-Comparison-Matrix.md).

- The standards matrix compares **system behavior and guarantees**.
- This matrix compares **concrete Beep files and responsibilities** to the subsystem they most closely resemble in mainstream broker implementations.

Use this document before refactoring. If one Beep file maps to multiple different broker subsystems, that is usually a signal that the file is carrying too many responsibilities and should be split by concern.

---

## How to read this matrix

- The mappings are by **responsibility**, not by class-name similarity.
- RabbitMQ often has the weakest direct match because its model is queue-centric rather than partition-centric.
- Some Beep files intentionally map to a mix of subsystems today. Those rows are design signals for Phase 01 and Phase 02, not documentation mistakes.

---

## File-to-Subsystem Matrix

| Beep file | Current Beep responsibility | Kafka closest subsystem | RabbitMQ closest subsystem | Pulsar closest subsystem | NATS JetStream closest subsystem | Planning implication |
| --- | --- | --- | --- | --- | --- | --- |
| [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs) | Local node identity, lifecycle, health, partition assignment tracking, runtime shell around coordinator | Broker runtime shell around broker services | Runtime node process plus queue-hosting responsibilities | Broker process runtime shell | Server node runtime shell | This file is still too broad. Phase 01 should split lifecycle, health, and partition ownership into partials. |
| [BeepStreamingCluster.cs](../../Engine/BeepStreamingCluster.cs) | Cluster bootstrap, node wiring, failover orchestration, rebalance entry point | Embedded cluster/bootstrap and broker wiring plus controller orchestration | Cluster formation and runtime orchestration | Broker bootstrap plus metadata/bootstrap wiring | Cluster bootstrap and route/meta wiring | Keep this as orchestration, not authority. It should consume membership and metadata services rather than become them. |
| [ClusterController.cs](../../Engine/ClusterController.cs) | Active controller leadership, failover, assignment orchestration, controller loop | KRaft controller / controller server | Cluster coordination and quorum-queue leadership management | Broker ownership and metadata coordination | Meta-group or stream leadership coordinator | This is the clearest control-plane file. It should move toward durable term-fenced authority in Phase 02. |
| [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs) | In-memory authoritative topology and partition state | Metadata log state machine and broker/topic metadata image | Durable cluster metadata store | Metadata store for brokers, topics, and ownership | JetStream meta RAFT state | This is the main gap file. It represents a production-grade subsystem but only in memory. |
| [PartitionAssigner.cs](../../Engine/PartitionAssigner.cs) | Partition leader, replica, and ISR placement logic | Partition and replica placement logic in the controller plane | Queue leader and replica placement policy | Topic partition ownership and placement logic | Stream placement and replica assignment logic | Keep this policy-focused. Do not let admin or probe logic leak into it. |
| [ConsumerGroupCoordinator.cs](../../Engine/ConsumerGroupCoordinator.cs) | Group membership, generations, heartbeats, offsets, rebalance state | Group coordinator | Consumer/subscription coordination around queues | Subscription coordinator and cursor ownership | Durable consumer manager | This subsystem is already Kafka-shaped. Later work should harden durability, not rename concepts. |
| [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) | Node lifecycle commands, discovery, config I/O, cluster commands, mapping, admin orchestration | AdminClient-facing orchestration plus broker registration tooling | Management API and cluster administration layer | Pulsar admin service layer | JetStream management API or CLI orchestration | This is currently several subsystems in one file. Phase 01 should split it aggressively by concern. |
| [INodeRegistry.cs](../../Engine/INodeRegistry.cs) | Operator-facing inventory of known remote nodes and statuses | Broker inventory/cache exposed to admin surfaces | Cluster status inventory | Broker registry/load inventory | Cluster/server info inventory | Treat this as a projection surface, not the authoritative membership plane. |
| [INodeRepository.cs](../../Engine/INodeRepository.cs) | Persistence for node registration and node config records | Broker registration persistence in metadata layer | Durable node and cluster database records | Metadata-store-backed broker registration | Persisted cluster/server records | The contract is mixing inventory persistence and membership authority. Phase 01 should clarify or split it. |
| [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs) | Probe loop that refreshes operator-visible remote-node status | Metadata refresh and broker health projection | Management health collector | Broker health/load reporter | Monitoring and server-state refresher | This should remain projection-only. It should never define membership truth. |
| [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) | Operator DTO for known nodes, role, status, URL, leader link | Broker description record | Node status record in management surfaces | Broker info/load report | Server info record | Rename or reshape mentally as a projection model, not a membership authority record. |
| [NodeSpec.cs](../../Engine/NodeSpec.cs) | Admin-side node registration/config spec | Broker registration intent plus static config shape | Node configuration intent | Broker config and registration intent | Server config intent | This should converge on the canonical node contract and typed role/state vocabulary. |
| [EventStreamingCoordinator.cs](../../Coordinator/EventStreamingCoordinator.cs) | Hot-path broker runtime for publish, consume, admin-adjacent runtime composition | Broker request path plus replica manager style coordination | Core queue-routing and message flow runtime | Broker service request path | Stream runtime path | This file is the right precedent for cohesive partial splits. It should stay runtime-focused, not absorb control-plane authority. |
| [BeepStreaming.cs](../../BeepStreaming.cs) | Public bootstrap and convenience factory for single-node and cluster startup | Bootstrap helpers and server creation entry points | Application bootstrap entry points | Broker bootstrap helpers | Server bootstrap entry points | Keep this thin. It should compose canonical runtime services rather than become another config surface. |
| [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs) | Canonical config parsing, normalized key model, typed projection to runtime options | Canonical server properties model plus config projection layer | Runtime config and definitions normalization layer | Broker config normalization and metadata projection layer | Server config normalization layer | This is a canonical boundary file. Extend it deliberately, but keep it cohesive and typed. |
| [BeepStreamConfigFile.Json.cs](../../BeepStreamConfigFile.Json.cs) | Canonical JSON and config-record mapping layer | Metadata/config serialization bridge | Config or definitions import-export bridge | Config and metadata serialization bridge | Config serialization bridge | Keep this split from the core config logic. It is a good partial-class precedent. |
| [BeepStreamHostConfiguration.cs](../../BeepStreamHostConfiguration.cs) | Host/env/CLI binding normalization into canonical engine keys | Startup config binding and override normalization | Environment and app-config binding layer | Startup binding normalization | Startup binding normalization | This should stay a translation layer only. Do not let it become a second config authority. |
| [BeepStreamingOptions.cs](../../BeepStreamingOptions.cs) | Typed runtime handoff from canonical config into node creation | Typed broker/server config object | Application runtime settings object | Broker runtime config object | Server runtime options object | This is where silent config drift becomes dangerous. Keep role and future membership fields explicit. |
| [BeepStreamRuntimeFactory.cs](../../BeepStreamRuntimeFactory.cs) | Composition root for node runtime services and node creation | Server composition root | Application supervision and runtime assembly root | Broker service composition root | Server and JetStream composition root | This file should remain the final typed handoff from config to runtime and should preserve canonical membership semantics unchanged. |

---

## Boundary Signals From The Matrix

### Files that currently straddle too many subsystems

- [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs)
- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)
- [INodeRepository.cs](../../Engine/INodeRepository.cs)

These are the clearest Phase 01 refactor targets because they currently span identity, lifecycle, persistence, discovery, orchestration, and projection concerns that mainstream systems keep in more explicit subsystem boundaries.

### Files that already represent the right boundary, but with insufficient durability

- [ClusterController.cs](../../Engine/ClusterController.cs)
- [ClusterMetadataStore.cs](../../Engine/ClusterMetadataStore.cs)
- [ConsumerGroupCoordinator.cs](../../Engine/ConsumerGroupCoordinator.cs)

These files are not conceptually wrong. Their main issue is that Beep has not yet given them the durable authority and replay/fencing semantics that Kafka, Pulsar, and JetStream expect.

### Files that should remain thin translation or composition layers

- [BeepStreaming.cs](../../BeepStreaming.cs)
- [BeepStreamHostConfiguration.cs](../../BeepStreamHostConfiguration.cs)
- [BeepStreamingOptions.cs](../../BeepStreamingOptions.cs)
- [BeepStreamRuntimeFactory.cs](../../BeepStreamRuntimeFactory.cs)

These files should stay narrow. If they grow new authority or business rules, Beep will recreate configuration and bootstrap drift in a new place.

---

## How this sharpens Phase 01

Phase 01 should use this matrix as a constraint:

1. Separate **membership authority** from **operator projection**.
2. Separate **runtime node behavior** from **admin orchestration**.
3. Keep **config normalization** distinct from **runtime composition**.
4. Split only where a Beep file currently spans multiple broker-style subsystems.
5. Avoid splitting files that already match one coherent subsystem and only need stronger durability.

That keeps the refactor aligned with mainstream broker architecture instead of turning the plan into a purely cosmetic class split.
