# Standards Comparison Matrix

**Date**: 2026-04-08  
**Scope**: Side-by-side comparison of Beep.StreamingEvents node behavior against Kafka, RabbitMQ, Pulsar, and NATS JetStream

---

## Purpose

This matrix makes the standards comparison sharper than the narrative summary in [Phase-00-Current-Node-Model-And-Standards-Review.md](Phase-00-Current-Node-Model-And-Standards-Review.md).

For the file-level ownership view that maps concrete Beep files to equivalent broker subsystems, see [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md).

It is not trying to say Beep should become an exact clone of any one system. The goal is to show which mental model it already resembles and which production-grade guarantees are still missing.

---

## Comparison Matrix

| Concern | Beep current | Kafka | RabbitMQ | Pulsar | NATS JetStream | Assessment for Beep |
| --- | --- | --- | --- | --- | --- | --- |
| Primary abstraction | Topics, partitions, leaders, replicas, consumer groups | Topics, partitions, leaders, ISR, consumer groups | Exchanges, queues, bindings, consumers | Topics, partitions, brokers, ledgers, subscriptions | Streams, consumers, replicas | Beep already thinks in a partitioned-broker model, so it is closer to Kafka, Pulsar, and JetStream than RabbitMQ. |
| Node role model | `ControllerBroker`, `Broker`, `Observer` | Brokers plus controller quorum in KRaft | Cluster nodes are more symmetric; queue leaders depend on queue type | Brokers front traffic; durable storage handled separately | Server cluster with stream and consumer leaders | Beep has a Kafka-like controller and broker vocabulary, but without equivalent control-plane durability. |
| Membership authority | Split between in-memory cluster metadata and operator/admin registry | Durable broker registration in metadata quorum | Cluster membership is first-class clustered state | Broker ownership and metadata are durable cluster concerns | RAFT-backed cluster metadata | Beep has the right concepts but no single authoritative membership plane yet. |
| Control-plane durability | In-memory metadata store | Durable KRaft metadata log and quorum | Durable clustered metadata with quorum-backed queue leadership options | Durable metadata service plus ledger-backed topic state | RAFT metadata groups for streams and consumers | This is the biggest standards gap in Beep. |
| Leader election | Single active controller with TTL renewal | Quorum-backed controller leadership | Queue leaders and clustered node coordination vary by queue type and cluster state | Broker ownership and leader election coordinated through durable metadata and storage layers | RAFT leader election | Beep has leader election, but not the fencing and quorum semantics expected in production systems. |
| Partition or queue ownership | Partition assignment exists and can rebalance | Partition leaders and replicas with durable epochs | Queue leaders, quorum queues, mirrored behavior depending on mode | Partitioned topics owned by brokers; storage ledger replicas behind them | Stream leaders and followers | Beep is operationally closer to Kafka than RabbitMQ because ownership is partition-centric. |
| Replica safety model | Replica and ISR-like state exists but is runtime-oriented | ISR, leader epochs, min-ISR, clean or unclean election policy | Quorum queues rely on replicated log consensus | Ledger ensemble and cursor durability drive safety | Replica quorum for stream state | Beep has the vocabulary, but the safety contract is not durable enough yet. |
| Consumer coordination | Group coordinator, heartbeats, generations, offsets | Mature consumer-group protocol and durable offset semantics | Consumer coordination is queue/subscription oriented, not Kafka-style groups | Subscription model with durable cursors and subscription types | Durable consumer state tied to streams | Beep consumer coordination is strongly Kafka-shaped. |
| Recovery after restart | Reconstruct from config and live re-registration | Replay from durable metadata and log state | Recover from durable cluster metadata and queue state | Recover from metadata plus durable storage layers | Recover from RAFT-backed metadata and stream state | Beep recovery is currently best-effort compared to mainstream systems. |
| Rolling operations | Rebalance and failover exist, but drain and handoff are not first-class | Rolling broker and leader movement are well understood | Cluster operations depend on queue mode and mirrored/quorum setup | Rolling broker operations are supported with durable metadata and storage | Cluster and stream leadership can move under RAFT rules | Beep needs explicit drain, handoff, and rolling restart workflows. |
| Operator mental model | Hybrid of broker runtime plus admin registry | Clear broker/controller model | Queue and exchange oriented cluster model | Broker plus storage tier model | Stream and consumer RAFT model | The cleanest target for Beep operators is Kafka-style terminology with stronger operator runbooks. |

---

## Direct Conclusions

1. Beep is **closest to Kafka** at the mental-model level.
   - It already uses controller and broker roles, partition ownership, replica sets, ISR-like state, and consumer-group coordination.

2. Beep has **partial overlap with Pulsar and NATS JetStream**.
   - It shares leader and replica concepts, but it does not yet have Pulsar's broker and durable-storage separation or JetStream's RAFT-backed stream and consumer authority.

3. Beep is **least similar to RabbitMQ**.
   - RabbitMQ is queue and exchange centric, while Beep's current implementation is already topic and partition centric.

4. The biggest missing standard is **durable control-plane authority**.
   - That is why the phase order prioritizes node membership and metadata authority before deeper replication or consumer work.

---

## Recommended Alignment Direction

Beep should align primarily with **Kafka-style broker semantics** while borrowing selected operational lessons from the other systems:

- Kafka for node identity, controller authority, partition ownership, consumer-group behavior, and drain semantics
- RabbitMQ for operator workflow clarity and maintenance runbooks
- Pulsar for clearer separation of metadata authority from runtime routing concerns
- NATS JetStream for compact, understandable durability and leadership language around stream and consumer ownership

That combination fits the architecture that already exists better than attempting to move the project toward a queue-centric RabbitMQ mental model.