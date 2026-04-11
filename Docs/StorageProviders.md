# Beep Streaming — Storage Providers Guide

## Overview

By default Beep Streaming stores events in memory — fast for development but volatile. For durable, production-grade setups you can plug in a **storage provider** that persists messages to disk or a database.

Three built-in providers ship with the library:

| Provider | Backing Store | Best For | Native Segment Catalog |
|----------|-------------|----------|------------------------|
| `FileBasedStorageProvider` | Append-only log files (Kafka-style) | High throughput, large volumes | Yes, via `IHotSegmentCatalog` |
| `SQLiteStorageProvider` | SQLite WAL-mode database | Single-node, moderate volumes | No, synthetic fallback |
| `LiteDBStorageProvider` | LiteDB embedded NoSQL | Embedded apps, simple deployments | No, synthetic fallback |

All providers implement `IStreamStorageProvider` and are interchangeable. Providers can also optionally
implement `IHotSegmentCatalog` when they can expose real closed segment boundaries for tier migration.

---

## 1. Architecture

```
                ┌──────────────────────┐
                │  EventStreaming       │
                │  Coordinator          │
                └────────┬─────────────┘
                         │ IBrokerAdapter
                ┌────────▼─────────────┐
                │  StorageBacked       │
                │  BrokerAdapter       │
                └────────┬─────────────┘
                         │ IStreamStorageProvider
         ┌───────────────┼───────────────┐
         ▼               ▼               ▼
  FileBasedStorage  SQLiteStorage   LiteDBStorage
  (log segments)    (WAL mode)      (collections)
```

The `StorageBackedBrokerAdapter` wraps any `IStreamStorageProvider` behind the `IBrokerAdapter` interface, so all coordinator features (publish, subscribe, consumer groups, interceptors) work transparently regardless of the underlying store.

---

## 2. Choosing a Provider

### File-Based (Recommended for Production)

- **Append-only log segments** with sparse offset indexes
- Highest throughput (O(1) writes, sequential I/O)
- Configurable segment size (default 100 MB)
- Supports retention/compaction at the segment level
- Suitable for multi-GB datasets

### SQLite

- **WAL mode** for concurrent reads and writes
- Table per partition — good isolation
- Familiar SQL queries for debugging and inspection
- Best when volumes are moderate (< 10 GB)
- Consumer offsets stored in dedicated `consumer_offsets` table

### LiteDB

- **Embedded NoSQL** — zero-config, single-file database
- Collection per topic-partition
- Good for desktop, mobile, and edge scenarios
- Simplest setup — just provide a file path

---

## 3. Configuration

### 3.1 Via Properties File

```properties
# File-based storage
storage.type=file
storage.file.data.dir=./data/streams
storage.file.segment.max.bytes=104857600
storage.file.index.interval=4096

# SQLite storage
storage.type=sqlite
storage.sqlite.connection.string=Data Source=./data/streams.db
storage.sqlite.max.batch.size=500

# LiteDB storage
storage.type=litedb
storage.litedb.connection.string=Filename=./data/streams.litedb
```

### 3.2 Via Code

```csharp
// File-based
var storage = new FileBasedStorageProvider(new Dictionary<string, string>
{
    ["storage.file.data.dir"] = "./data/streams",
    ["storage.file.segment.max.bytes"] = "104857600"
});

var node = BeepStreaming.CreateWithStorage(storage, options);

// SQLite
var storage = new SQLiteStorageProvider(new Dictionary<string, string>
{
    ["storage.sqlite.connection.string"] = "Data Source=./data/streams.db"
});

// LiteDB
var storage = new LiteDBStorageProvider(new Dictionary<string, string>
{
    ["storage.litedb.connection.string"] = "Filename=./data/streams.litedb"
});
```

### 3.3 Via Factory (Config Auto-Detection)

```csharp
// The factory reads storage.type and creates the appropriate provider
var node = BeepStreaming.CreateFromConfig("node.properties");
```

If the resolved config enables tiered storage (`tier.enabled=true`), the same shared runtime bootstrap also
creates the tier migration service and object-store-backed tier path instead of falling back to the broker-only
in-memory node factory.

Within that shared bootstrap, `tier.object.store.provider=filesystem` uses the built-in local blob store,
while `tier.object.store.provider=objectstore` or `beep` adapts the richer `IBeepObjectStore` API back into
the provider-facing `IBlobObjectStore` contract used by tier migration.

---

## 4. Configuration Properties Reference

### File-Based

| Key | Default | Description |
|-----|---------|-------------|
| `storage.file.data.dir` | `./beep-storage` | Root directory for log segments |
| `storage.file.segment.max.bytes` | `104857600` (100 MB) | Max bytes per segment before rolling |
| `storage.file.index.interval` | `4096` | Bytes between sparse index entries |

### SQLite

| Key | Default | Description |
|-----|---------|-------------|
| `storage.sqlite.connection.string` | `Data Source=beep_streams.db` | SQLite connection string |
| `storage.sqlite.max.batch.size` | `500` | Max messages per batch insert |

### LiteDB

| Key | Default | Description |
|-----|---------|-------------|
| `storage.litedb.connection.string` | `Filename=beep_streams.litedb` | LiteDB connection string |

---

## 5. IStreamStorageProvider Interface

All storage providers implement:

```csharp
public interface IStreamStorageProvider : IDisposable
{
    Task InitializeAsync(CancellationToken ct = default);
    Task<bool> TopicExistsAsync(string topic, CancellationToken ct = default);
    Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken ct = default);
    Task DeleteTopicAsync(string topic, CancellationToken ct = default);

    Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken ct = default);
    Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken ct = default);
    Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken ct);
    Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken ct = default);
    Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken ct = default);
    Task<TopicMetadata?> GetTopicMetadataAsync(string topic, CancellationToken ct = default);
}
```

Providers that expose durable segment boundaries can optionally add:

```csharp
public interface IHotSegmentCatalog
{
    Task<IReadOnlyList<HotSegmentDescriptor>> ListSegmentsAsync(
        string topic,
        int partition,
        CancellationToken cancellationToken = default);
}
```

`TierMigrationService` prefers this catalog when available. `FileBasedStorageProvider` implements it and returns
closed log segments, while providers without it continue to use the synthetic hot-segment fallback.

---

## 6. Implementing a Custom Provider

```csharp
public class MyCustomStorageProvider : IStreamStorageProvider
{
    public Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken ct)
    {
        // Write to your backing store
    }

    public Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken ct)
    {
        // Read from your backing store
    }

    // ... remaining methods
}

// Use it:
var node = BeepStreaming.CreateWithStorage(new MyCustomStorageProvider(), options);
```

---

## 7. Performance Considerations

- **File-based**: Sequential writes are very fast. Use SSD for best latency. Segment rollover is O(1).
- **SQLite**: Enable WAL mode (done automatically). Use batch inserts for high throughput.
- **LiteDB**: Good for < 1M messages per collection. Consider file-based for larger datasets.

## 8. Decision Matrix

Use this matrix to select the right provider for each concern in your deployment.

### Storage Provider Decision Matrix

| Criteria | InMemory | File-Based | SQLite | LiteDB |
|----------|----------|-----------|--------|--------|
| **Durability** | None (volatile) | High (fsync per segment) | High (WAL mode) | High (single file) |
| **Scale Profile** | Small (< 100K msgs) | Large (multi-GB) | Medium (< 10 GB) | Small-Medium (< 1M per collection) |
| **Throughput** | Highest (no I/O) | High (sequential I/O) | Medium (SQL overhead) | Medium (BSON overhead) |
| **Failure Behavior** | Data lost on process exit | Recoverable from last segment | Recoverable from WAL | Recoverable from journal |
| **Cross-Platform** | Yes | Yes (consistent sanitization) | Yes (Microsoft.Data.Sqlite) | Yes (LiteDB managed) |
| **Multi-Process Safe** | No (single process) | No (single writer) | Yes (WAL mode) | No (single process) |
| **Query Support** | None (offset scan) | None (offset scan) | SQL queries | LINQ queries |
| **Recommended Use** | Dev, testing, ephemeral | Production, high volume | Production, moderate volume | Desktop, embedded, edge |

### Per-Concern Provider Support Matrix

| Concern | InMemory | SQLite | LiteDB | File | Redis (planned) | SQL Server (planned) | PostgreSQL (planned) |
|---------|----------|--------|--------|------|-----------------|---------------------|---------------------|
| **Storage (IStreamStorageProvider)** | ✅ | ✅ | ✅ | ✅ | — | — | — |
| **Idempotency (IIdempotencyStore)** | ✅ | — | — | — | Planned | Planned | Planned |
| **Dead Letter (IDeadLetterWriter)** | ✅ | — | — | — | Planned | Planned | Planned |
| **Outbox (IOutboxStore)** | ✅ | — | — | — | Planned | Planned | Planned |
| **Checkpoint (ICheckpointStore)** | ✅ | ✅* | ✅* | ✅* | Planned | Planned | Planned |
| **Saga State (ISagaStateStore)** | ✅ | — | — | — | Planned | Planned | Planned |
| **Leader Election (ILeaderElection)** | ✅ | — | — | — | Planned | — | — |
| **Distributed Lock (IDistributedLock)** | ✅ | — | — | — | Planned | — | — |

*Checkpoint support is built into the `IStreamStorageProvider` implementations via `CommitOffsetAsync`/`GetCommittedOffsetAsync`.

### Provider Selection Guidance

1. **Development / Unit Testing**: Use InMemory for all concerns. Zero setup, fast, disposable.
2. **Single-Node Production**: Use File-Based storage + InMemory for remaining concerns (idempotency, DLQ, outbox). Upgrade individual concerns as provider implementations become available.
3. **Desktop / Embedded**: Use LiteDB storage. Simple single-file deployment.
4. **Multi-Process / Shared Storage**: Use SQLite storage (WAL mode allows concurrent access).
5. **Distributed Production** (future): Use Redis for idempotency and locks, SQL Server or PostgreSQL for outbox and saga state.

---

## 9. Provider Folder Layout

After the provider-first refactor, providers are organized as:

```
Providers/
├── InMemory/
│   ├── InMemoryBrokerAdapter.cs
│   ├── InMemoryStorageProvider.cs
│   ├── InMemoryLeaderElection.cs
│   ├── InMemoryDistributedLock.cs
│   ├── InMemoryLagMonitor.cs
│   ├── InMemoryBatchAccumulator.cs
│   ├── InMemoryTenantRegistry.cs
│   ├── DefaultSerializerAndRegistry.cs
│   ├── InMemoryStreamSchemaRegistry.cs
│   ├── JsonSchemaAwareSerializer.cs
│   └── Stores/
│       ├── InMemoryCheckpointStore.cs
│       ├── InMemoryIdempotencyStore.cs
│       ├── InMemoryDeadLetterWriter.cs
│       ├── InMemoryOutboxStore.cs
│       ├── InMemorySagaStateStore.cs
│       ├── InMemoryEventStore.cs
│       ├── InMemoryPayloadStore.cs
│       ├── InMemoryDistributedStateStore.cs
│       ├── InMemoryDlqReprocessor.cs
│       ├── InMemoryOffsetSeeker.cs
│       ├── InMemoryMaterializedView.cs
│       └── InMemoryWindowedStore.cs
├── File/
│   └── FileBasedStorageProvider.cs
├── SQLite/
│   └── SQLiteStorageProvider.cs
├── LiteDB/
│   └── LiteDBStorageProvider.cs
├── Redis/          (planned)
├── SqlServer/      (planned)
└── PostgreSql/     (planned)
```

See [InMemoryFileMap.md](InMemoryFileMap.md) for the complete file inventory and classification.

---

## 10. Related Documentation

- [ConfigurationReference.md](ConfigurationReference.md) — Full config properties
- [InMemoryFileMap.md](InMemoryFileMap.md) — InMemory file inventory and classification
- [ArchitectureOverview.md](ArchitectureOverview.md) — Overall architecture
- [GettingStarted.md](GettingStarted.md) — Quick start
- [ArchitectureOverview.md](ArchitectureOverview.md) — Platform architecture
