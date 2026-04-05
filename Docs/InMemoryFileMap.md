# InMemory File Map

## Purpose

This document inventories every file in the `InMemory/` folder, classifies each as **provider implementation**, **feature helper**, or **cross-cutting utility**, and specifies the planned destination after the provider-first refactor.

---

## Classification Legend

| Category | Definition |
|----------|-----------|
| **Provider** | Persists or reads state via an in-memory backend. Provider-specific storage mechanics. |
| **Feature** | Controls lifecycle, routing, replay, saga, telemetry, or orchestration behavior. |
| **Cross-Cutting** | Serializer, schema, interception, or utility abstractions shared across providers. |

---

## File Inventory

| File | Class(es) | Implements | Category | Responsibility | Destination |
|------|-----------|------------|----------|---------------|-------------|
| `InMemoryBrokerAdapter.cs` | `InMemoryBrokerAdapter` | `IBrokerAdapter`, `IDisposable` | Provider | In-memory pub-sub broker with per-topic channel fan-out, multi-subscriber support | `Providers/InMemory/InMemoryBrokerAdapter.cs` |
| `InMemoryCheckpointStore.cs` | `InMemoryCheckpointStore` | `ICheckpointStore` | Provider | Dictionary-backed checkpoint storage; commit, get, prune, list by consumer group | `Providers/InMemory/Stores/InMemoryCheckpointStore.cs` |
| `InMemoryStores.cs` | `InMemoryIdempotencyStore`, `InMemoryDeadLetterWriter` | `IIdempotencyStore`, `IDeadLetterWriter` | Provider | Idempotency claim with TTL expiry; dead-letter write, query, replay, purge | `Providers/InMemory/Stores/InMemoryIdempotencyStore.cs`, `Providers/InMemory/Stores/InMemoryDeadLetterWriter.cs` |
| `InMemoryOutboxStore.cs` | `InMemoryOutboxStore` | `IOutboxStore` | Provider | ConcurrentDictionary-backed outbox; insert, fetch-pending, mark-dispatched, purge | `Providers/InMemory/Stores/InMemoryOutboxStore.cs` |
| `InMemorySagaStateStore.cs` | `InMemorySagaStateStore<TState>` | `ISagaStateStore<TState>` | Provider | Saga state persistence with optimistic concurrency via version tracking | `Providers/InMemory/Stores/InMemorySagaStateStore.cs` |
| `InMemoryEventStore.cs` | `InMemoryEventStore` | `IEventStore` | Provider | Thread-safe event sourcing store with per-stream locking and optimistic concurrency | `Providers/InMemory/Stores/InMemoryEventStore.cs` |
| `InMemoryPayloadStore.cs` | `InMemoryPayloadStore` | `IPayloadStore`, `IAsyncDisposable` | Provider | Claim-check payload store with SHA-256 checksum verification and TTL background GC | `Providers/InMemory/Stores/InMemoryPayloadStore.cs` |
| `InMemoryDistributedLock.cs` | `InMemoryDistributedLock` | `IDistributedLock` | Provider | Named locks via per-name `SemaphoreSlim` with TTL-based expiry | `Providers/InMemory/InMemoryDistributedLock.cs` |
| `InMemoryDistributedStateStore.cs` | `InMemoryDistributedStateStore<T>` | `IDistributedStreamStateStore<T>` | Provider | Optimistic-concurrency key-value state store with change watchers and lazy TTL expiry | `Providers/InMemory/Stores/InMemoryDistributedStateStore.cs` |
| `InMemoryLeaderElection.cs` | `InMemoryLeaderElection` | `ILeaderElection`, `IDisposable` | Provider | Leader election backed by `InMemoryDistributedLock`; fan-out change notifications | `Providers/InMemory/InMemoryLeaderElection.cs` |
| `InMemoryDlqReprocessor.cs` | `InMemoryDlqReprocessor` | `IDlqReprocessor` | Provider | Per-topic dead-letter queue processing; peek, reprocess, purge; dry-run mode | `Providers/InMemory/Stores/InMemoryDlqReprocessor.cs` |
| `InMemoryLagMonitor.cs` | `InMemoryLagMonitor` | `IConsumerLagMonitor`, `IDisposable` | Provider | Tracks published HWM vs committed offsets per topic/consumerGroup for lag estimation | `Providers/InMemory/InMemoryLagMonitor.cs` |
| `InMemoryOffsetSeeker.cs` | `InMemoryOffsetSeeker` | `IOffsetSeeker` | Provider | Per-topic/partition offset tracking; seek by earliest, latest, specific, or timestamp | `Providers/InMemory/Stores/InMemoryOffsetSeeker.cs` |
| `InMemoryMaterializedView.cs` | `InMemoryMaterializedView<TKey,TValue>` | `IMaterializedView<TKey,TValue>` | Provider | ConcurrentDictionary-backed materialized view with Put/Delete and `OnUpdated` events | `Providers/InMemory/Stores/InMemoryMaterializedView.cs` |
| `InMemoryWindowedStore.cs` | `InMemoryWindowedStore<TKey,TValue>` | `IWindowedStore<TKey,TValue>` | Provider | Windowed key-value store; put, get, fetch-range, purge by time window bounds | `Providers/InMemory/Stores/InMemoryWindowedStore.cs` |
| `InMemoryBatchAccumulator.cs` | `InMemoryBatchAccumulator<T>` | `IBatchAccumulator<T>`, `IAsyncDisposable` | Provider | Channel-backed batch accumulator; triggers on size, count, age, or idle via timer | `Providers/InMemory/InMemoryBatchAccumulator.cs` |
| `InMemoryTenantRegistry.cs` | `InMemoryTenantRegistry` | `ITenantStreamRegistry` | Provider | Tenant registration/query with channel-based lifecycle event fan-out | `Providers/InMemory/InMemoryTenantRegistry.cs` |
| `InMemorySchemaRegistry.cs` | `InMemoryStreamSchemaRegistry` | `ISchemaRegistry` | Cross-Cutting | Full schema registry with auto-incrementing IDs, version history, backward compatibility checks | `Providers/InMemory/InMemoryStreamSchemaRegistry.cs` |
| `DefaultSerializerAndRegistry.cs` | `JsonEventSerializer`, `InMemorySchemaRegistry` | `IEventSerializer`, `IEventSchemaRegistry` | Cross-Cutting | Default JSON serializer (System.Text.Json) and simple schema registry keyed by subject | `Providers/InMemory/DefaultSerializerAndRegistry.cs` |
| `JsonSchemaAwareSerializer.cs` | `JsonSchemaAwareSerializer<T>` | `ISchemaAwareSerializer<T>` | Cross-Cutting | JSON serializer with Confluent wire-format header (magic byte + 4-byte schema ID) | `Providers/InMemory/JsonSchemaAwareSerializer.cs` |

---

## Storage Providers (in `Storage/` folder)

These provider implementations are already separated in `Storage/` and will migrate to `Providers/`:

| File | Class | Category | Destination |
|------|-------|----------|-------------|
| `InMemoryStorageProvider.cs` | `InMemoryStorageProvider` | Provider | `Providers/InMemory/InMemoryStorageProvider.cs` |
| `FileBasedStorageProvider.cs` | `FileBasedStorageProvider` | Provider | `Providers/File/FileBasedStorageProvider.cs` |
| `SQLiteStorageProvider.cs` | `SQLiteStorageProvider` | Provider | `Providers/SQLite/SQLiteStorageProvider.cs` |
| `LiteDBStorageProvider.cs` | `LiteDBStorageProvider` | Provider | `Providers/LiteDB/LiteDBStorageProvider.cs` |
| `StorageBackedBrokerAdapter.cs` | `StorageBackedBrokerAdapter` | Cross-Cutting | Stays in `Storage/` (provider-agnostic bridge) |

---

## Summary

| Category | Count |
|----------|-------|
| Provider (InMemory) | 17 |
| Cross-Cutting (InMemory) | 3 |
| Provider (Storage) | 4 |
| Cross-Cutting (Storage) | 1 |
| **Total** | **25** |
