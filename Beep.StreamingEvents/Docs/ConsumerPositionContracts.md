# Consumer Position Contracts

Two separate interfaces in `Beep.StreamingEvents` track "where a consumer has read to",
at two different abstraction layers with incompatible schemas.

---

## Layering diagram

```
┌─────────────────────────────────────────────────────────┐
│  Application pipeline  (StreamConsumerRuntime)          │
│  ICheckpointStore  (DataManagementModelsStandard)       │
│  Key:  string partitionKey                              │
│  Data: topic, consumerGroup, partitionKey,              │
│        OffsetToken (string), SequenceNumber, CommittedAt│
└─────────────────────────┬───────────────────────────────┘
                          │  separate abstraction level
┌─────────────────────────▼───────────────────────────────┐
│  Broker cluster group protocol  (cluster engine)        │
│  IConsumerOffsetStore                                   │
│  Key:  int partition + long offset                      │
│  Data: groupId, topic, partition, offset                │
│  Canonical impl: StorageBackedOffsetStore               │
│  Users: ConsumerGroupCoordinator,                       │
│         StorageBackedBrokerAdapter                      │
└─────────────────────────────────────────────────────────┘
```

---

## Why two interfaces?

| Dimension | `IConsumerOffsetStore` | `ICheckpointStore` |
|-----------|------------------------|---------------------|
| Partition key | `int partition` | `string partitionKey` |
| Offset type | `long offset` | `string OffsetToken` (portable) |
| Timestamp | No | Yes — `CommittedAt` (`DateTimeOffset`) |
| Extra context | `groupId` | `ConsumerGroup`, `EventId` |
| Used by | `ConsumerGroupCoordinator`, `StorageBackedBrokerAdapter` | `StreamConsumerRuntime` |
| Layer | Broker / cluster infrastructure | Application message pipeline |
| Lifecycle | Committed per group-protocol rebalance | Committed per successfully processed batch |

### Schema incompatibility

`IConsumerOffsetStore` uses `int partition` (Kafka protocol integer semantics).  
`ICheckpointStore` uses `string partitionKey` (application-defined routing key, may be a topic name, shard ID, or composite key).

There is no lossless general mapping between the two without knowing the specific topic's partition assignment scheme.

---

## When is each used?

### `IConsumerOffsetStore`

1. `ConsumerGroupCoordinator.HeartbeatLoop` — fetches last committed offset to resume a rebalanced partition
2. `StorageBackedBrokerAdapter.CommitAsync` — persists consumer group offsets to the durable storage layer after broker acknowledgement
3. `ConsumerGroupCoordinator.RebalanceAsync` — reads offsets during partition assignment to determine where each consumer should start

### `ICheckpointStore`

1. `StreamConsumerRuntime` — commits a checkpoint after each successfully processed message
2. On restart, `StreamConsumerRuntime` loads the last checkpoint to determine the starting offset token for the broker subscriber

---

## Rule

**Never implement an adapter from `ICheckpointStore` to `IConsumerOffsetStore` or vice versa**
without first producing a bijective mapping document that demonstrates lossless round-trip semantics:

- `string partitionKey ↔ int partition` — requires knowing the topic's partition count and assignment function
- `string OffsetToken ↔ long offset` — only valid if the token is guaranteed to be a parseable `long`

If both conditions are documented and verified for a specific topic, an adapter is acceptable.
Without that document, treat them as incompatible.

---

## Related types

| Type | Interface | Layer | Location |
|------|-----------|-------|----------|
| `StorageBackedOffsetStore` | `IConsumerOffsetStore` | Cluster | `Beep.StreamingEvents/Storage/` |
| `InMemoryCheckpointStore` | `ICheckpointStore` | Pipeline | `Beep.StreamingEvents/Providers/InMemory/` |
| `FileCheckpointStore` | `ICheckpointStore` | Pipeline | `Beep.StreamingEvents/Providers/File/` |
| `LiteDBCheckpointStore` | `ICheckpointStore` | Pipeline | `Beep.StreamingEvents.LiteDB/` |
| `ConsumerGroupCoordinator` | uses `IConsumerOffsetStore` | Cluster engine | `Beep.StreamingEvents/Engine/` |
| `StorageBackedBrokerAdapter` | uses `IConsumerOffsetStore` | Cluster engine | `Beep.StreamingEvents/Engine/` |
| `StreamConsumerRuntime` | uses `ICheckpointStore` | App pipeline | `Beep.StreamingEvents/` |

---

## See also

- `IConsumerOffsetStore.cs` — broker group protocol offset contract (XML doc)
- `StreamCheckpoint.cs` (in `DataManagementModelsStandard`) — application checkpoint contract
- `BeepStreamRuntimeFactory.cs` — wires both stores during node construction
