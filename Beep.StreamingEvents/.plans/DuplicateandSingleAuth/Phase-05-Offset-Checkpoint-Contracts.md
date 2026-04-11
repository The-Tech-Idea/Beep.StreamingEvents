# Phase 05 — Offset and Checkpoint Contracts

**Status:** Pending  
**Prerequisites:** Phase 00 (inventory) — can run in parallel with Phase 04  
**Risk:** Low — documentation and XML comments only; no code changes

---

## Objective

Make it impossible for a developer to confuse `IConsumerOffsetStore` (broker group protocol) with `ICheckpointStore` (application pipeline position) without reading explicit guidance. Both interfaces must have cross-references and the distinction must be explained in a canonical Markdown doc.

---

## In scope

- XML documentation on `IConsumerOffsetStore`
- XML documentation on `ICheckpointStore` (locate the definition file during implementation)
- XML documentation on `StorageBackedOffsetStore`
- New file `Beep.StreamingEvents/Docs/ConsumerPositionContracts.md`

## Out of scope

- Any code changes — this phase is documentation only
- Changes to `ConsumerGroupCoordinator`, `StorageBackedBrokerAdapter`, or `StreamConsumerRuntime`

---

## Target files

| Path | Change type | Risk |
|------|------------|------|
| `Beep.StreamingEvents/IConsumerOffsetStore.cs` | XML doc | L |
| `Beep.StreamingEvents/…/ICheckpointStore` (locate during impl) | XML doc | L |
| `Beep.StreamingEvents/Storage/StorageBackedOffsetStore.cs` | XML doc | L |
| `Beep.StreamingEvents/Docs/ConsumerPositionContracts.md` | New doc file | L |

---

## Interface comparison table

| Aspect | `IConsumerOffsetStore` | `ICheckpointStore` |
|--------|------------------------|---------------------|
| Partition key type | `int partition` | `string partitionKey` |
| Offset type | `long offset` | Embedded in `CheckpointRecord` |
| Extra context fields | `groupId`, `topic` | `topic`, `consumerGroup`, `CommittedAt` (`DateTimeOffset`) |
| Timestamp tracking | No | Yes — `CommittedAt` |
| Used by | `ConsumerGroupCoordinator`, `StorageBackedBrokerAdapter` | `BeepStreamRuntimeServices`, `StreamConsumerRuntime` |
| Scope | **Broker cluster group protocol** | **Application-level stream-processing position** |
| Provider interface | `IStreamStorageProvider.CommitOffsetAsync / GetCommittedOffsetAsync` | `ICheckpointStore.CommitAsync / GetAsync` |
| Layer | Cluster / infrastructure | Application pipeline |
| Created by | `IBeepStreamProviderFactory.CreateConsumerOffsetStore` | `IBeepStreamProviderFactory.CreateCheckpointStore` |

---

## XML doc: `IConsumerOffsetStore`

Add to the interface declaration:

```xml
/// <summary>
/// Persists committed consumer group offsets at the <b>broker cluster group protocol</b> level.
/// <para>
/// Partitions are identified by integer partition index and long offset value —
/// the same semantics as Kafka-compatible offset commit/fetch protocol.
/// This interface is used by <see cref="ConsumerGroupCoordinator"/> for group membership
/// rebalance tracking and by <see cref="StorageBackedBrokerAdapter"/> for durable offset persistence.
/// </para>
/// <para>
/// <b>Do not confuse with <see cref="ICheckpointStore"/>.</b>
/// <c>ICheckpointStore</c> tracks application-level stream-processing positions
/// with string partition keys and <see cref="DateTimeOffset"/> timestamps.
/// The two interfaces model the same underlying concept at different abstraction layers
/// with incompatible schemas — they must never be merged or treated as equivalent.
/// See <c>Docs/ConsumerPositionContracts.md</c> for the full layering diagram.
/// </para>
/// </summary>
/// <seealso cref="ICheckpointStore"/>
/// <seealso cref="StorageBackedOffsetStore"/>
/// <seealso cref="ConsumerGroupCoordinator"/>
```

---

## XML doc: `ICheckpointStore`

Add to the interface declaration (locate file during implementation):

```xml
/// <summary>
/// Persists application-level stream-processing checkpoint records.
/// <para>
/// Partitions are identified by a <c>string partitionKey</c>. Each checkpoint record
/// includes the topic, consumer group, partition key, and a <see cref="DateTimeOffset"/>
/// commit timestamp. This interface is used by the message pipeline's
/// <c>StreamConsumerRuntime</c> to record the last successfully processed position
/// so processing can resume after a restart.
/// </para>
/// <para>
/// <b>Do not confuse with <see cref="IConsumerOffsetStore"/>.</b>
/// <c>IConsumerOffsetStore</c> operates at the broker cluster group protocol level
/// with integer partition indices — it is used by cluster components, not by the application pipeline.
/// See <c>Docs/ConsumerPositionContracts.md</c> for the full layering diagram.
/// </para>
/// </summary>
/// <seealso cref="IConsumerOffsetStore"/>
```

---

## XML doc: `StorageBackedOffsetStore`

```xml
/// <summary>
/// Bridges cluster-level offset persistence to the underlying <see cref="IStreamStorageProvider"/>.
/// <para>
/// Implements <see cref="IConsumerOffsetStore"/> by delegating to
/// <see cref="IStreamStorageProvider.CommitOffsetAsync"/> and
/// <see cref="IStreamStorageProvider.GetCommittedOffsetAsync"/>.
/// This is the canonical storage-backed implementation for cluster group protocol offsets.
/// </para>
/// <para>
/// This class does <b>not</b> implement <see cref="ICheckpointStore"/> — see the
/// <c>Docs/ConsumerPositionContracts.md</c> layering diagram for why they are separate.
/// </para>
/// </summary>
```

---

## New doc: `Beep.StreamingEvents/Docs/ConsumerPositionContracts.md`

```markdown
# Consumer Position Contracts

Two separate interfaces in Beep.StreamingEvents track "where a consumer has read to",
at two different abstraction layers with incompatible schemas.

## Layering diagram

\```
┌─────────────────────────────────────────────────────┐
│  Application pipeline (StreamConsumerRuntime)       │
│  ICheckpointStore                                   │
│  Key:  string partitionKey                          │
│  Data: topic, consumerGroup, partitionKey,          │
│        CommittedAt (DateTimeOffset)                 │
└──────────────────────┬──────────────────────────────┘
                       │  separate abstraction level
┌──────────────────────▼──────────────────────────────┐
│  Broker cluster group protocol                      │
│  IConsumerOffsetStore                               │
│  Key:  int partition + long offset                  │
│  Data: groupId, topic, partition, offset            │
│  Implementations: StorageBackedOffsetStore          │
│  Users: ConsumerGroupCoordinator, StorageBackedBrokerAdapter │
└─────────────────────────────────────────────────────┘
\```

## Why two interfaces?

- **Schema incompatibility:** `IConsumerOffsetStore` uses `int partition` (Kafka protocol semantics);
  `ICheckpointStore` uses `string partitionKey` (application-defined routing key).
- **Lifecycle difference:** Cluster offsets are committed per-group-rebalance;
  checkpoints are committed per-processed-batch by the application pipeline.
- **Timestamp:** Only `ICheckpointStore` records `CommittedAt` — the application cares when
  a position was last checkpointed; the cluster protocol does not.

## Rule

**Never implement an adapter from `ICheckpointStore` to `IConsumerOffsetStore` or vice versa**
without first producing a bijective mapping document that maps `string partitionKey ↔ int partition`
with lossless round-trip semantics for your specific topic configuration.

## Related types

| Type | Interface | Layer |
|------|-----------|-------|
| `StorageBackedOffsetStore` | `IConsumerOffsetStore` | Cluster |
| `InMemoryCheckpointStore` | `ICheckpointStore` | Pipeline |
| `FileCheckpointStore` | `ICheckpointStore` | Pipeline |
| `LiteDBCheckpointStore` | `ICheckpointStore` | Pipeline |
| `ConsumerGroupCoordinator` | uses `IConsumerOffsetStore` | Cluster engine |
| `StreamConsumerRuntime` | uses `ICheckpointStore` | App pipeline |
```

---

## Implementation checklist

- [ ] Locate `ICheckpointStore` definition file (grep: `interface ICheckpointStore`)
- [ ] Add XML doc to `IConsumerOffsetStore.cs` as specified above
- [ ] Add XML doc to `ICheckpointStore` definition file as specified above
- [ ] Add XML doc to `Storage/StorageBackedOffsetStore.cs` as specified above
- [ ] Create `Beep.StreamingEvents/Docs/` directory if it does not exist
- [ ] Write `Beep.StreamingEvents/Docs/ConsumerPositionContracts.md` with content above
- [ ] Verify `dotnet build` — no compilation errors from XML doc changes

---

## Intentional behavior changes

None — documentation only.

---

## Verification

```bash
dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj
```

---

## Rollback

Remove XML doc additions and delete `Docs/ConsumerPositionContracts.md`.

---

## Follow-ups

- If a `StorageBackedCheckpointStore` adapter is ever needed in the future, this doc defines the bijective mapping requirement that must be satisfied first.
- Add `ConsumerPositionContracts.md` to the project `README.md` "Architecture" section link list.
