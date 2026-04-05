# Phase 19 — KV & Object Store

> **Goal**: Admin pages for the built-in Key-Value store and Object/Blob store — bucket
> management, entry CRUD, search, and storage usage monitoring.  
> **Reference**: Redis Commander / MinIO Console / Consul KV UI.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 04 (shared components).

---

## Core DTOs (from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`)

| DTO | Description |
|-----|-------------|
| `KvBucketDto` | Bucket name, entry count, size, TTL policy |
| `KvEntryDto` | Key, value (string), TTL, created/updated timestamps |
| `ObjectBucketDto` | Bucket name, object count, total size |
| `ObjectEntryDto` | Key, content type, size, metadata, timestamps |

## Admin Methods (IStreamingAdminService)

**KV Store:**
- `ListKvBucketsAsync(ct)` / `CreateKvBucketAsync(dto, ct)` / `DeleteKvBucketAsync(name, ct)`
- `GetKvEntryAsync(bucket, key, ct)` / `PutKvEntryAsync(bucket, dto, ct)` / `DeleteKvEntryAsync(bucket, key, ct)`
- `ListKvEntriesAsync(bucket, prefix, ct)`

**Object Store:**
- `ListObjectBucketsAsync(ct)` / `CreateObjectBucketAsync(dto, ct)` / `DeleteObjectBucketAsync(name, ct)`
- `GetObjectEntryAsync(bucket, key, ct)` / `PutObjectEntryAsync(bucket, dto, ct)` / `DeleteObjectEntryAsync(bucket, key, ct)`
- `ListObjectEntriesAsync(bucket, prefix, ct)`

---

## UI Wireframe

```
Key-Value Store                               Object Store
══════════════════════════════                ══════════════════════════════
[KV Buckets] [Object Buckets]    ← Tab navigation

KV Buckets
────────────────────────────────────────────
Name         Entries  Size     TTL Policy   Actions
config         42     128 KB   None         [⋮]
sessions      1,204   4.2 MB   30 min       [⋮]
cache           89    512 KB   5 min        [⋮]
                        [+ Create Bucket]

─── Bucket: config ─────────────────────────
🔍 Filter by key prefix...

Key                    Value (preview)           TTL    Actions
app.name               "BeepStreaming"            —     [Edit] [Delete]
app.version            "3.0.1"                    —     [Edit] [Delete]
feature.dark-mode      "true"                     —     [Edit] [Delete]
                                        [+ Add Entry]
```

---

## TODO Checklist

### 19-A — KV/Object Store Page (Tabbed)

**Folder**: `Components/Pages/KvObjectStore/`

#### `KvObjectStorePage.razor`
- [ ] `@page "/kv-store"`
- [ ] `MudTabs`: KV Buckets, Object Buckets
- [ ] Each tab shows bucket list and entry viewer

#### `KvObjectStorePage.razor.cs`
- [ ] `IState<KvStoreState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → dispatch `LoadKvBucketsAction`

---

### 19-B — KV Bucket List & Entry Viewer

#### `KvBucketList.razor`
- [ ] `MudTable`: Name, Entry Count, Size, TTL Policy, Actions
- [ ] `[+ Create Bucket]` → `CreateKvBucketDialog`
- [ ] Click row → loads entries in `KvEntryViewer`

#### `KvEntryViewer.razor`
- [ ] `[Parameter] public string BucketName { get; set; }`
- [ ] Key prefix filter
- [ ] `MudTable`: Key, Value (truncated), TTL, Actions (Edit, Delete)
- [ ] `[+ Add Entry]` → `KvEntryDialog`
- [ ] Click row → expands full value (syntax-highlighted JSON if applicable)

#### `KvEntryDialog.razor`
- [ ] `MudDialog` — Key (required), Value (multiline JSON editor), TTL (optional)
- [ ] Edit mode: key read-only, value editable
- [ ] `[Cancel]` / `[Save]`

---

### 19-C — Object Bucket List & Entry Viewer

#### `ObjectBucketList.razor`
- [ ] `MudTable`: Name, Object Count, Total Size, Actions
- [ ] `[+ Create Bucket]` → `CreateObjectBucketDialog`

#### `ObjectEntryViewer.razor`
- [ ] `[Parameter] public string BucketName { get; set; }`
- [ ] Key prefix filter
- [ ] `MudTable`: Key, Content Type, Size (human-readable), Actions (Download, Delete)
- [ ] Upload button → file upload dialog

---

### 19-D — API Endpoints (ApiService)

#### `KvObjectStoreEndpoints.cs` (partial)

**KV endpoints:**
- [ ] `GET    /api/kv/buckets`                  → `admin.ListKvBucketsAsync(ct)`
- [ ] `POST   /api/kv/buckets`                  → `admin.CreateKvBucketAsync(dto, ct)`
- [ ] `DELETE /api/kv/buckets/{name}`            → `admin.DeleteKvBucketAsync(name, ct)`
- [ ] `GET    /api/kv/buckets/{bucket}/entries`  → `admin.ListKvEntriesAsync(bucket, prefix, ct)`
- [ ] `GET    /api/kv/buckets/{bucket}/{key}`    → `admin.GetKvEntryAsync(bucket, key, ct)`
- [ ] `PUT    /api/kv/buckets/{bucket}/{key}`    → `admin.PutKvEntryAsync(bucket, dto, ct)`
- [ ] `DELETE /api/kv/buckets/{bucket}/{key}`    → `admin.DeleteKvEntryAsync(bucket, key, ct)`

**Object endpoints:**
- [ ] `GET    /api/objects/buckets`                  → `admin.ListObjectBucketsAsync(ct)`
- [ ] `POST   /api/objects/buckets`                  → `admin.CreateObjectBucketAsync(dto, ct)`
- [ ] `DELETE /api/objects/buckets/{name}`            → `admin.DeleteObjectBucketAsync(name, ct)`
- [ ] `GET    /api/objects/buckets/{bucket}/entries`  → `admin.ListObjectEntriesAsync(bucket, prefix, ct)`
- [ ] `GET    /api/objects/buckets/{bucket}/{key}`    → `admin.GetObjectEntryAsync(bucket, key, ct)`
- [ ] `PUT    /api/objects/buckets/{bucket}/{key}`    → `admin.PutObjectEntryAsync(bucket, dto, ct)`
- [ ] `DELETE /api/objects/buckets/{bucket}/{key}`    → `admin.DeleteObjectEntryAsync(bucket, key, ct)`
- [ ] All endpoints return `OperationResult<T>`

---

### 19-E — Fluxor State (Web.Web)

**Folder**: `Store/KvStore/`

#### `KvStoreState.cs`
- [ ] `record KvStoreState(ImmutableList<KvBucketDto> KvBuckets, ImmutableList<KvEntryDto> KvEntries, ImmutableList<ObjectBucketDto> ObjectBuckets, ImmutableList<ObjectEntryDto> ObjectEntries, string? SelectedKvBucket, string? SelectedObjectBucket, bool IsLoading, string? Error)`

#### `KvStoreActions.cs`, `KvStoreReducers.cs`, `KvStoreEffects.cs`
#### `IKvStoreApiClient.cs` + `KvStoreApiClient.cs`

---

### 19-F — Form Models (Web.Web)

**Folder**: `Models/KvStore/`

- [ ] `KvBucketCreateFormModel.cs` — `Name`, `TtlPolicy`
- [ ] `KvEntryFormModel.cs` — `Key`, `Value`, `TtlSeconds`
- [ ] `ObjectBucketCreateFormModel.cs` — `Name`

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/KvObjectStore/
    KvObjectStorePage.razor / .razor.cs
    KvBucketList.razor / KvEntryViewer.razor / KvEntryDialog.razor
    ObjectBucketList.razor / ObjectEntryViewer.razor
  Store/KvStore/
    KvStoreState.cs / KvStoreFeature.cs / KvStoreActions.cs
    KvStoreReducers.cs / KvStoreEffects.cs
    IKvStoreApiClient.cs / KvStoreApiClient.cs
  Models/KvStore/
    KvBucketCreateFormModel.cs / KvEntryFormModel.cs / ObjectBucketCreateFormModel.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    KvObjectStoreEndpoints.cs
```

---

*← [Phase 18 — Geo-Replication](Phase-18-GeoReplication.md) | [Phase 20 — Rate Limits & Quotas](Phase-20-RateLimitsQuotas.md) →*
