# Phase 18 — KV / Object Store (R3)

**Goal**: Manage key-value buckets and object buckets from the CLI, plus key-level get/put/list
operations for interactive use.

**Estimated effort**: 3 days
**Prerequisite**: Phase 0 (DI). `IStreamingAdminService` KV/Object methods
must be available in the engine.

---

## R3 Service Methods Used

From `IStreamingAdminService`:
```csharp
// KV Buckets
ListKvBucketsAsync()                                     → IReadOnlyList<KvBucketSummaryDto>
CreateKvBucketAsync(CreateKvBucketViewModel)              → KvBucketDetailDto
DeleteKvBucketAsync(string bucketName)                    → bool
GetKvBucketStatusAsync(string bucketName)                 → KvBucketDetailDto
// Object Buckets
ListObjectBucketsAsync()                                  → IReadOnlyList<ObjectBucketSummaryDto>
CreateObjectBucketAsync(CreateObjectBucketViewModel)      → ObjectBucketDetailDto
DeleteObjectBucketAsync(string bucketName)                → bool
GetObjectBucketStatusAsync(string bucketName)             → ObjectBucketDetailDto
// Key-Level Operations
KvGetAsync(string bucket, string key)                     → KvEntryDto
KvPutAsync(string bucket, string key, string value)       → KvEntryDto
KvListKeysAsync(string bucket)                            → IReadOnlyList<string>
```

---

## Command Tree

### KV Buckets
```
beep-stream kv bucket list                            All KV buckets
beep-stream kv bucket create <name> [options]         Create a KV bucket
    --history <n>  --ttl <seconds>  --max-size <bytes>  --max-keys <n>
beep-stream kv bucket delete <name>  [--confirm]
beep-stream kv bucket status <name>                   Bucket stats
```

### KV Key-Level
```
beep-stream kv get    <bucket> <key>                  Get value by key
beep-stream kv put    <bucket> <key> <value>          Put value
    [--value-from-file <path>]                        Read value from file instead
beep-stream kv keys   <bucket>                        List all keys in bucket
```

### Object Buckets
```
beep-stream object bucket list                        All object buckets
beep-stream object bucket create <name> [options]     Create an object bucket
    --chunk-size <bytes>  --max-object-size <bytes>
beep-stream object bucket delete <name>  [--confirm]
beep-stream object bucket status <name>               Bucket stats
```

REPL aliases: `kv bucket list`, `kv get <bucket> <key>`, `object bucket list`, etc.

---

## Command Details

### `kv bucket list`

```
KV Buckets (3)
┌──────────────────────┬───────────┬──────────────┬──────────────┐
│ Bucket               │ Keys      │ Revisions    │ Size         │
├──────────────────────┼───────────┼──────────────┼──────────────┤
│ config-store         │ 42        │ 128          │ 24 KB        │
│ session-cache        │ 1,204     │ 3,612        │ 1.2 MB       │
│ feature-flags        │ 15        │ 30           │ 4 KB         │
└──────────────────────┴───────────┴──────────────┴──────────────┘
```

### `kv get <bucket> <key>`

```
Bucket : config-store
Key    : app.theme
Value  : dark
Rev    : 3
```

### `object bucket list`

```
Object Buckets (2)
┌──────────────────────┬───────────┬──────────────┐
│ Bucket               │ Objects   │ Total Size   │
├──────────────────────┼───────────┼──────────────┤
│ media-uploads        │ 2,340     │ 1.8 GB       │
│ report-exports       │ 156       │ 420 MB       │
└──────────────────────┴───────────┴──────────────┘
```

---

## Deliverables

- [ ] `Commands/Kv/KvBucketListCommand.cs`
- [ ] `Commands/Kv/KvBucketCreateCommand.cs`
- [ ] `Commands/Kv/KvBucketDeleteCommand.cs`
- [ ] `Commands/Kv/KvBucketStatusCommand.cs`
- [ ] `Commands/Kv/KvGetCommand.cs`
- [ ] `Commands/Kv/KvPutCommand.cs`
- [ ] `Commands/Kv/KvKeysCommand.cs`
- [ ] `Commands/Object/ObjectBucketListCommand.cs`
- [ ] `Commands/Object/ObjectBucketCreateCommand.cs`
- [ ] `Commands/Object/ObjectBucketDeleteCommand.cs`
- [ ] `Commands/Object/ObjectBucketStatusCommand.cs`
- [ ] `Rendering/KvBucketTableRenderer.cs`
- [ ] `Rendering/ObjectBucketTableRenderer.cs`
- [ ] Register `kv` and `object` branches in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`
