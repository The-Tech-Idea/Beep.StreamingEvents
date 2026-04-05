# Phase 12 — Storage Admin

> **Goal**: View and manage storage providers — show current backend status, switch active provider, trigger
> live migration between backends, run backup/restore operations, display per-partition file/segment info,
> and manage tiered storage distribution.  
> **Reference**: Kafka Log Segment Viewer / LiteDB Studio / Storage admin panels in enterprise brokers.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 04 (shared components).

---

## R3 Alignment Notes

> **Core DTOs** — Use from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`:
> `StorageStatsDto`, `TierDistributionDto`, `MigrationStatusDto`, `StorageProviderDto`.
> Do **not** create duplicate ViewModels for data transfer.
>
> **New admin methods** (IStreamingAdminService):
> - `GetStorageStatsAsync(ct)` / `GetTierDistributionAsync(ct)`
> - `GetMigrationStatusAsync(migrationId, ct)` / `VerifyMigrationAsync(migrationId, ct)`
> - `SwitchStorageProviderAsync(providerId, ct)` / `StartMigrationAsync(dto, ct)`
>
> **No CQRS** — Endpoints call `IStreamingAdminService` directly (see Phase 02).
>
> **SignalR push** — `MigrationProgressViewModel` exists in `Web.Contracts`.

---

## UI Wireframe

```
Storage Administration
══════════════════════════════════════════════════════════════

Current Backend: ● file  (2.4 GB used, 97.6 GB free)

Available Providers
────────────────────────────────────────────────────────────
Provider   Type      Status     Connected   Storage Used
file       File Log  ● Active   ✓           2.4 GB
sqlite     SQLite    ○ Standby  ✓           450 MB
litedb     LiteDB    ○ Standby  ✓           120 MB
memory     In-Memory ○ Stopped  —           —

[Switch Active Provider]   [Run Migration]   [Backup Now]

─── Partition Storage View ──────────────────────────────────
Topic: [orders ▼]   Partition: [0 ▼]

Segment File          Size     Oldest Msg       Newest Msg
orders-0-00000.log    128 MB   2026-03-01       2026-03-10
orders-0-00001.log     64 MB   2026-03-10       2026-03-20
orders-0-00002.log     12 MB   2026-03-20       now

─── Backup / Restore ────────────────────────────────────────
Last Backup: 2026-03-27 02:00 UTC   Size: 1.2 GB   [Restore]
[+ New Backup]   [View Backup History]
```

---

## TODO Checklist

### 12-A — Storage Overview Page

**Folder**: `Components/Pages/Storage/`

#### `StorageOverviewPage.razor`
- [ ] `@page "/storage"`
- [ ] Header KPI row: Current Backend, Total Used, Free Space, Active Segments
- [ ] `MudTable` of available providers: Provider name, Type (chip), Status (Active/Standby/Stopped), Connected (icon), Storage Used, Actions
- [ ] Actions per row: Set Active, Test Connection, View Config, Disconnect
- [ ] `[Switch Active Provider]` button (disabled if already active) → `SwitchProviderDialog`
- [ ] `[Run Migration]` button → `StorageMigrationDialog`
- [ ] `[Backup Now]` button → `BackupDialog`

#### `StorageOverviewPage.razor.cs`
- [ ] `IState<StorageState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → `LoadStorageProvidersAction`
- [ ] `SwitchProvider(string providerId)` → confirm dialog, dispatch `SwitchStorageProviderCommand`
- [ ] `RunMigration()` → open `StorageMigrationDialog`
- [ ] `BackupNow()` → open `BackupDialog`

---

### 12-B — Provider Config Panel

**Folder**: `Components/Shared/Storage/`

#### `ProviderConfigPanel.razor`
- [ ] `[Parameter] public StorageProviderViewModel Provider { get; set; } = null!`
- [ ] Shows provider-specific config key/value table (editable)
- [ ] File provider: `data.dir`, `segment.bytes`, `retention.ms`, `retention.bytes`
- [ ] SQLite provider: `connection.string`, `wal.mode`, `page.size`
- [ ] LiteDB provider: `db.path`, `initial.size`
- [ ] `[Test Connection]` button inline
- [ ] `[Save Config]` → dispatch `UpdateStorageProviderConfigCommand`

#### `ProviderConfigPanel.razor.cs`
- [ ] `LocalConfig Dictionary<string, string>` — local copy for editing
- [ ] `TestConnection()` → dispatch `TestStorageConnectionAction`
- [ ] `SaveConfig()` → dispatch `UpdateStorageProviderConfigCommand(Provider.Id, LocalConfig)`

---

### 12-C — Switch Provider Dialog

**Folder**: `Components/Pages/Storage/`

#### `SwitchProviderDialog.razor`
- [ ] `MudDialog`
- [ ] Current provider: read-only label
- [ ] Target provider: `MudSelect` (all available providers except current)
- [ ] Warning: "Switching provider affects new messages only. Existing messages remain on the current backend."
- [ ] Graceful shutdown option (checkbox): flush pending messages before switching
- [ ] `[Cancel]` / `[Switch]`

#### `SwitchProviderDialog.razor.cs`
- [ ] `[Parameter] public string CurrentProviderId { get; set; } = ""`
- [ ] `SwitchRequest Model { get; set; } = new()`
- [ ] `Submit()` → validate → dispatch `SwitchStorageProviderCommand`

---

### 12-D — Live Migration Dialog

**Folder**: `Components/Pages/Storage/`

#### `StorageMigrationDialog.razor`
- [ ] `MudDialog`
- [ ] Source Provider: `MudSelect` (current active pre-selected)
- [ ] Target Provider: `MudSelect` (different from source)
- [ ] Scope: All Topics / Selected Topics (multi-select tree)
- [ ] Strategy: Copy-Then-Switch / Shadow-Write (dual-write during migration)
- [ ] Dry-run preview checkbox
- [ ] Progress section (visible after start): `MudProgressLinear`, current topic/partition, ETA
- [ ] `[Cancel]` / `[Start Migration]` / `[Abort]` (during migration)

#### `StorageMigrationDialog.razor.cs`
- [ ] `MigrationRequest Model { get; set; } = new()`
- [ ] `MigrationProgress? Progress { get; set; }` — set from SignalR updates
- [ ] `StartMigration()` → dispatch `StartStorageMigrationCommand`
- [ ] `AbortMigration()` → dispatch `AbortStorageMigrationCommand`
- [ ] Subscribe to SignalR `storage-migration-progress` group

---

### 12-E — Partition Storage Viewer

**Folder**: `Components/Pages/Storage/`

#### `PartitionStorageViewer.razor`
- [ ] `@page "/storage/partitions"`
- [ ] Topic selector + Partition selector (cascading dropdowns)  
- [ ] Segment file table: File name, Size (human-readable), Oldest Msg Timestamp, Newest Msg Timestamp, Actions (Delete Old Segment — with guard)
- [ ] Storage summary: total segments, total size, retention window
- [ ] `[Compact Now]` button → dispatch `RunLogCompactionCommand`
- [ ] `[Delete Old Segments]` → confirmation, dispatch `DeleteOldSegmentsCommand`

#### `PartitionStorageViewer.razor.cs`
- [ ] `string SelectedTopic { get; set; } = ""`
- [ ] `int SelectedPartition { get; set; } = 0`
- [ ] `OnTopicChanged` / `OnPartitionChanged` → reload segment data
- [ ] Dispatch `LoadPartitionSegmentsAction(topic, partition)` on change

---

### 12-F — Backup / Restore Page

**Folder**: `Components/Pages/Storage/`

#### `BackupRestorePage.razor`
- [ ] `@page "/storage/backup"`
- [ ] Last backup summary card: timestamp, size, status
- [ ] `MudTable` of backup history: ID, Timestamp, Size, Scope, Status, Actions (Download, Restore, Delete)
- [ ] `[+ New Backup]` → `BackupDialog`
- [ ] `[Restore]` per row → `RestoreDialog`

#### `BackupRestorePage.razor.cs`
- [ ] `OnInitializedAsync` → `LoadBackupHistoryAction`
- [ ] `RestoreBackup(string backupId)` → confirm, dispatch `RestoreBackupCommand`
- [ ] `DeleteBackup(string backupId)` → confirm, dispatch `DeleteBackupCommand`

#### `BackupDialog.razor`
- [ ] Backup Scope: All / Selected Topics
- [ ] Destination: local path or configured remote store
- [ ] Compression: None / GZip / Brotli
- [ ] `[Start Backup]` → dispatch `StartBackupCommand`

#### `RestoreDialog.razor`
- [ ] Shows backup metadata (timestamp, size, scope)
- [ ] Restore Mode: Full Overwrite / Merge
- [ ] Target Provider: `MudSelect`
- [ ] Big warning box for overwrite mode
- [ ] `[Cancel]` / `[Restore]`

---

### 12-G — API Endpoints (ApiService)

**Folder**: `Endpoints/` in `Beep.StreamingEvents.Web.ApiService`

#### `StorageEndpoints.cs` (partial)
- [ ] `GET  /api/storage/providers`                    → `admin.GetStorageProvidersAsync(ct)`
- [ ] `GET  /api/storage/stats`                        → `admin.GetStorageStatsAsync(ct)` (R3)
- [ ] `GET  /api/storage/tiers`                        → `admin.GetTierDistributionAsync(ct)` (R3)
- [ ] `GET  /api/storage/providers/{id}/config`        → `admin.GetProviderConfigAsync(id, ct)`
- [ ] `PUT  /api/storage/providers/{id}/config`        → `admin.UpdateProviderConfigAsync(id, dto, ct)`
- [ ] `POST /api/storage/providers/{id}/test`          → `admin.TestStorageConnectionAsync(id, ct)`
- [ ] `POST /api/storage/switch`                       → `admin.SwitchStorageProviderAsync(id, ct)`
- [ ] `POST /api/storage/migrate`                      → `admin.StartMigrationAsync(dto, ct)`
- [ ] `GET  /api/storage/migrate/{id}`                 → `admin.GetMigrationStatusAsync(id, ct)` (R3)
- [ ] `POST /api/storage/migrate/{id}/verify`          → `admin.VerifyMigrationAsync(id, ct)` (R3)
- [ ] `DELETE /api/storage/migrate`                    → `admin.AbortMigrationAsync(ct)`
- [ ] `GET  /api/storage/partitions/{topic}/{partition}` → `admin.GetPartitionSegmentsAsync(topic, partition, ct)`
- [ ] `POST /api/storage/compact/{topic}/{partition}`  → `admin.RunLogCompactionAsync(topic, partition, ct)`
- [ ] `GET  /api/storage/backups`                      → `admin.GetBackupHistoryAsync(ct)`
- [ ] `POST /api/storage/backups`                      → `admin.StartBackupAsync(dto, ct)`
- [ ] `POST /api/storage/backups/{id}/restore`         → `admin.RestoreBackupAsync(id, dto, ct)`
- [ ] `DELETE /api/storage/backups/{id}`               → `admin.DeleteBackupAsync(id, ct)`
- [ ] All endpoints return `OperationResult<T>` from core

---

### ~~12-H — CQRS Handlers~~ (REMOVED — R3)

> **R3 change**: No CQRS/MediatR. Endpoints in `StorageEndpoints.cs` call
> `IStreamingAdminService` methods directly. All command/query handler files
> are eliminated.

---

### 12-I — Fluxor State (Web.Web)

**Folder**: `Store/Storage/`

#### `StorageState.cs`
- [ ] `record StorageState(ImmutableList<StorageProviderViewModel> Providers, ProviderConfigViewModel? EditingConfig, ImmutableList<SegmentInfoViewModel> Segments, ImmutableList<BackupInfoViewModel> BackupHistory, MigrationProgressViewModel? MigrationProgress, bool IsLoading, string? Error)`

#### `StorageActions.cs`
- [ ] `LoadStorageProvidersAction`, `LoadStorageProvidersSuccessAction`
- [ ] `LoadProviderConfigAction`, `LoadProviderConfigSuccessAction`
- [ ] `UpdateStorageProviderConfigAction`
- [ ] `SwitchStorageProviderAction`
- [ ] `StartStorageMigrationAction`, `PushMigrationProgressAction`
- [ ] `LoadPartitionSegmentsAction`, `LoadPartitionSegmentsSuccessAction`
- [ ] `RunLogCompactionAction`, `DeleteOldSegmentsAction`
- [ ] `LoadBackupHistoryAction`, `LoadBackupHistorySuccessAction`
- [ ] `StartBackupAction`, `RestoreBackupAction`, `DeleteBackupAction`

#### `StorageReducers.cs` + `StorageEffects.cs`
#### `IStorageApiClient.cs` + `StorageApiClient.cs`

---

### 12-J — Domain Models (Web.Web — form models only)

> **R3 change**: Core DTOs (`StorageStatsDto`, `StorageProviderDto`, `TierDistributionDto`,
> `MigrationStatusDto`) exist in `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`.
> `MigrationProgressViewModel` is in `Web.Contracts`. Only create web-only form models.

**Folder**: `Models/Storage/` in `Beep.StreamingEvents.Web.Web`

- [ ] `SwitchProviderFormModel.cs` — `TargetProviderId`, `GracefulShutdown` (bool)
- [ ] `MigrationRequestFormModel.cs` — `SourceProvider`, `TargetProvider`, `Scope`, `Strategy`, `DryRun`
- [ ] `BackupRequestFormModel.cs` — `Scope`, `Destination`, `Compression`
- [ ] `RestoreRequestFormModel.cs` — `BackupId`, `RestoreMode`, `TargetProvider`

---

## Verification Criteria

- [ ] Provider list loads with correct status chips per provider
- [ ] Switch Provider is disabled for the already-active provider
- [ ] Migration dialog shows live progress updates via SignalR push (Phase 15)
- [ ] Segment viewer cascades correctly: change topic → reload partitions → reload segments
- [ ] Backup history table shows all columns including human-readable size
- [ ] Restore dialog blocks confirm until mode is explicitly chosen
- [ ] Log compaction dispatches command and shows success snackbar
- [ ] All command handlers validate preconditions (e.g., cannot delete active provider's data)
- [ ] One class per file; no business logic in `.razor` files

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/Storage/
    StorageOverviewPage.razor
    StorageOverviewPage.razor.cs
    SwitchProviderDialog.razor
    SwitchProviderDialog.razor.cs
    StorageMigrationDialog.razor
    StorageMigrationDialog.razor.cs
    PartitionStorageViewer.razor
    PartitionStorageViewer.razor.cs
    BackupRestorePage.razor
    BackupRestorePage.razor.cs
    BackupDialog.razor
    RestoreDialog.razor
    RestoreDialog.razor.cs
  Components/Shared/Storage/
    ProviderConfigPanel.razor
    ProviderConfigPanel.razor.cs
  Store/Storage/
    StorageState.cs
    StorageFeature.cs
    StorageActions.cs
    StorageReducers.cs
    StorageEffects.cs
    IStorageApiClient.cs
    StorageApiClient.cs
  Models/Storage/
    StorageProviderViewModel.cs
    ProviderConfigViewModel.cs
    SegmentInfoViewModel.cs
    BackupInfoViewModel.cs
    MigrationProgressViewModel.cs
    SwitchRequest.cs
    MigrationRequest.cs
    BackupRequest.cs
    RestoreRequest.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    StorageEndpoints.cs
  CQRS/Storage/
    Queries/
      GetStorageProvidersQueryHandler.cs
      GetProviderConfigQueryHandler.cs
      TestStorageConnectionQueryHandler.cs
      GetPartitionSegmentsQueryHandler.cs
      GetBackupHistoryQueryHandler.cs
    Commands/
      UpdateStorageProviderConfigCommandHandler.cs
      SwitchStorageProviderCommandHandler.cs
      StartStorageMigrationCommandHandler.cs
      AbortStorageMigrationCommandHandler.cs
      RunLogCompactionCommandHandler.cs
      DeleteOldSegmentsCommandHandler.cs
      StartBackupCommandHandler.cs
      RestoreBackupCommandHandler.cs
      DeleteBackupCommandHandler.cs
```

---

*← [Phase 11 — Observability](Phase-11-Observability.md) | [Phase 13 — Security](Phase-13-Security.md) →*
