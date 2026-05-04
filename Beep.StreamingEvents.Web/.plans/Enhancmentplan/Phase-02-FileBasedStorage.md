# Phase 2: File-Based Storage (Replace In-Memory Defaults)

**Status:** TODO | **Priority:** HIGH | **Estimate:** 24-40 hours | **Duration:** 3-5 days

---

## Goal

Make `FileBasedStorageProvider` the default storage backend instead of `InMemoryStorageProvider`, ensuring data persists across application restarts like Kafka.

---

## Why Is It In-Memory Today?

The codebase has a complete `FileBasedStorageProvider` at `Providers/File/FileBasedStorageProvider.cs` that implements Kafka-style file segment storage. However, it is **never the default**:

**Root cause in `BeepStreamRuntimeFactory.cs` (line 149):**
```csharp
var hotStorage = options.StorageProvider ?? new InMemoryStorageProvider();
```

When no `StorageProvider` is explicitly configured, it falls back to `InMemoryStorageProvider`. All 12+ supporting stores (checkpoint, event, offset, DLQ, etc.) also default to in-memory implementations.

**`FileProviderFactory` exists** at `Providers/File/FileProviderFactory.cs` but is only used when a `BeepStreamConfigFile` is explicitly loaded and configured.

---

## Current Storage Architecture

### Storage Providers
| Provider | File | Purpose |
|----------|------|---------|
| `InMemoryStorageProvider` | `Providers/InMemory/InMemoryStorageProvider.cs` | RAM-only, lost on restart |
| `FileBasedStorageProvider` | `Providers/File/FileBasedStorageProvider.cs` | Kafka-style file segments on disk |
| `StorageBackedBrokerAdapter` | `Storage/StorageBackedBrokerAdapter.cs` | Wraps any `IStreamStorageProvider` as broker |
| `TieredReadRouter` | `Storage/TieredReadRouter.cs` | Routes reads across hot/warm/cold tiers |
| `FileSystemObjectStore` | `Storage/FileSystemObjectStore.cs` | File-based blob/object store |

### Stores That Need File-Backed Versions
| Interface | Current Default | File-Backed Needed |
|-----------|----------------|-------------------|
| `ICheckpointStore` | `InMemoryCheckpointStore` | Yes |
| `IEventStore` | `InMemoryEventStore` | Yes |
| `IOffsetSeeker` | `InMemoryOffsetSeeker` | Yes |
| `IIdempotencyStore` | `InMemoryIdempotencyStore` | Yes |
| `IOutboxStore` | `InMemoryOutboxStore` | Yes |
| `IDeadLetterWriter` | `InMemoryDeadLetterWriter` | Yes |
| `ISchemaRegistry` | `InMemorySchemaRegistry` | Yes |
| `ISagaStateStore` | `InMemorySagaStateStore` | Yes |
| `ITenantStreamRegistry` | `InMemoryTenantRegistry` | Yes |
| `ISnapshotStore` | `InMemorySnapshotStore` | Yes |
| `IDistributedLock` | `InMemoryDistributedLock` | Yes |
| `ILeaderElection` | `InMemoryLeaderElection` | Yes |

---

## 2.1 Core Storage Provider Changes

### `BeepStreamRuntimeFactory.cs`
**Change line 149** from:
```csharp
var hotStorage = options.StorageProvider ?? new InMemoryStorageProvider();
```
To:
```csharp
var hotStorage = options.StorageProvider ?? CreateDefaultFileStorage();
```

Add helper method:
```csharp
private static IStreamStorageProvider CreateDefaultFileStorage()
{
    var dataDir = Environment.GetEnvironmentVariable("BEEP_DATA_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BeepStreaming", "data");
    Directory.CreateDirectory(dataDir);
    return new FileBasedStorageProvider(dataDir);
}
```

### `BeepStreaming.cs`
- `CreateSingleNode()` should default to `FileBasedStorageProvider` instead of `InMemoryBrokerAdapter`
- Keep `CreateInMemory()` as explicit opt-in for testing/dev
- Add `CreateFromFile(string dataDirectory)` factory method

---

## 2.2 File-Backed Store Implementations

Create all in `Beep.StreamingEvents/Providers/File/Stores/`:

### Design Pattern for Each Store
Each file-backed store should:
1. Use a configurable base directory (subdirectory of the main data dir)
2. Serialize data to JSON files
3. Support concurrent access (file locks or append-only patterns)
4. Handle corruption recovery (backup files, validation on load)
5. Implement the same interface as its in-memory counterpart

### File Structure
```
data/
├── topics/           # FileBasedStorageProvider (segments)
│   └── {topic}/
│       └── partition-{n}/
│           └── segment-{offset}.log
├── checkpoints/      # FileCheckpointStore
│   └── {group}/{topic}/{partition}.json
├── events/           # FileEventStore
│   └── {eventId}.json
├── offsets/          # FileOffsetSeeker
│   └── {group}/{topic}/{partition}.json
├── idempotency/      # FileIdempotencyStore
│   └── {producerId}.json
├── outbox/           # FileOutboxStore
│   └── {entryId}.json
├── dlq/              # FileDeadLetterWriter
│   └── {entryId}.json
├── schemas/          # FileSchemaRegistry
│   └── {subject}/
│       └── v{version}.json
├── sagas/            # FileSagaStateStore
│   └── {sagaId}.json
├── tenants/          # FileTenantRegistry
│   └── {tenantId}.json
├── snapshots/        # FileSnapshotStore
│   └── {key}.json
├── locks/            # FileDistributedLock
│   └── {resource}.lock
└── election/         # FileLeaderElection
    └── leader.json
```

---

## 2.3 Configuration System

### `BeepStreamConfigFile` Storage Section
```json
{
  "storage": {
    "provider": "file",
    "dataDirectory": "./data/beep-streaming",
    "segmentSizeBytes": 1073741824,
    "maxSegmentsPerPartition": 100,
    "flushIntervalMs": 1000,
    "compressionEnabled": false
  },
  "tieredStorage": {
    "enabled": false
  }
}
```

### Environment Variables
- `BEEP_DATA_DIR` — Override default data directory
- `BEEP_STORAGE_PROVIDER` — Force storage provider (`file`, `memory`, `azure`, `aws`)

---

## 2.4 Migration Path

1. **Startup detection:** On startup, check if data directory exists
2. **First-run wizard:** If no data directory exists, offer to create one
3. **In-memory export:** If running in-memory mode, offer to export data to file storage before shutdown
4. **Backward compatibility:** `CreateInMemory()` must still work for tests and dev

---

## Deliverables

- [ ] Default node creation uses file-based storage
- [ ] Data persists across application restarts
- [ ] All 12 stores have file-backed implementations
- [ ] Configuration file support for storage settings
- [ ] `CreateInMemory()` still works for testing
- [ ] Environment variable support (`BEEP_DATA_DIR`)
- [ ] All unit tests pass
- [ ] All integration tests pass
- [ ] Benchmark: file storage within 2x of in-memory for typical workloads

---

## Dependencies

- Phase 1 should be completed first (fix broken pages)
- `FileBasedStorageProvider` already exists and is functional
- `FileProviderFactory` already exists as a reference

---

## Risk Mitigation

| Risk | Mitigation |
|------|-----------|
| File I/O performance | Use async I/O, buffer writes, memory-map read segments |
| File corruption | Write to temp file then rename, keep backup copies |
| Concurrent access | Use `FileStream` with `FileShare.Read`, file locks for writes |
| Large segment files | Split into fixed-size segments like Kafka, compact old segments |
