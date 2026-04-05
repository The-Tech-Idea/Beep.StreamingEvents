# Phase 10 — Tenant Management

> **Goal**: Full multi-tenancy admin — CRUD tenants, configure per-tenant quotas, view per-tenant topic/group
> isolation, migrate tenant data, and manage tenant lifecycle (suspend / activate / retire).  
> **Reference**: Confluent Cloud Organization Admin / Redpanda Cloud Namespace Console.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 04 (shared components).

---

## R3 Alignment Notes

> **Core DTOs** — Use from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`:
> `TenantDto`, `TenantCreateDto`, `TenantUpdateDto`, `TenantQuotaDto`, `TenantStreamEvent`.
> Do **not** create duplicate ViewModels; only add web-only form models.
>
> **Lifecycle methods** — R3 expanded tenant lifecycle beyond suspend/resume:
> - `SuspendTenantAsync(tenantId)` / `ActivateTenantAsync(tenantId)` / `RetireTenantAsync(tenantId)`
> - `ListTenantsAsync()` / `GetTenantAsync(tenantId)` / `CreateTenantAsync(dto)` / `UpdateTenantAsync(dto)` / `DeleteTenantAsync(tenantId)`
> - `GetTenantQuotaAsync(tenantId)` / `UpdateTenantQuotaAsync(tenantId, dto)`
>
> **No CQRS** — Endpoints call `IStreamingAdminService` directly (see Phase 02).
> Remove all command/query handler files from this phase; ApiService endpoint methods
> invoke the admin service and return `OperationResult<T>`.
>
> **QuotaEnforcementService** — Already exists in core. Web endpoints expose it; don't recreate.
>
> **Contracts ViewModels** — `Web.Contracts` has no tenant-specific SignalR VM, but the
> `IStreamingAdminClient` HTTP surface covers all tenant methods. Reference from Phase 03.

---

## UI Wireframe

```
Tenant Management
══════════════════════════════════════════════════════════════

[+ Create Tenant]             🔍 Search tenants...

Name          Topics  Groups  Quota Used  Status     Actions
──────────────────────────────────────────────────────────
tenant-alpha    12       4    450/500 MB  ● Active   [⋮]
tenant-beta      3       1     80/200 MB  ● Active   [⋮]
tenant-gamma     0       0       0 MB     ○ Suspend  [⋮]

─── Tenant Detail: tenant-alpha ─────────────────────────────
[Overview] [Topics] [Consumer Groups] [Quotas] [Settings]

  Quota Limits          Used / Max
  ─────────────────────────────────
  Storage               450 MB / 500 MB  ████████░░
  Throughput In         4.2 MB/s / 10    ████░░░░░░
  Throughput Out        1.1 MB/s / 20    █░░░░░░░░░
  Topics                12 / 50
  Consumer Groups        4 / 20
```

---

## TODO Checklist

### 10-A — Tenant List Page

**Folder**: `Components/Pages/Tenant/`

#### `TenantList.razor`
- [ ] `@page "/tenants"`  
- [ ] `MudTable` with columns: Name (link), Topic Count, Group Count, Quota Used (progress bar), Status (chip), Actions menu
- [ ] Status chip: Active (green), Suspended (orange), Retired (grey), Provisioning (blue)
- [ ] `[+ Create Tenant]` button → opens `CreateTenantDialog`
- [ ] Row actions menu: View, Edit Quotas, Suspend/Resume, Migrate, Delete
- [ ] Search filter bound to `TenantState.SearchTerm`
- [ ] Empty state card when no tenants exist

#### `TenantList.razor.cs`
- [ ] `IState<TenantState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → dispatch `LoadTenantsAction`
- [ ] `FilteredTenants` computed from `State.Value.Tenants` filtered by `SearchTerm`
- [ ] `CreateTenant()` → open `CreateTenantDialog`
- [ ] `SuspendTenant(string id)` / `ActivateTenant(string id)` / `RetireTenant(string id)` → dispatch with confirm dialog
- [ ] `DeleteTenant(string id)` → confirm dialog, dispatch `DeleteTenantAction`

---

### 10-B — Tenant Detail Page (tabbed)

**Folder**: `Components/Pages/Tenant/`

#### `TenantDetail.razor`
- [ ] `@page "/tenants/{TenantId}"`
- [ ] Breadcrumb: Home › Tenants › `{TenantId}`
- [ ] `MudTabs`: Overview, Topics, Consumer Groups, Quotas, Settings
- [ ] **Overview tab**: Summary cards (topic count, group count, message rate, storage used)
- [ ] **Topics tab**: filtered `TopicList` component scoped to tenant namespace
- [ ] **Consumer Groups tab**: filtered `ConsumerGroupList` component scoped to tenant
- [ ] **Quotas tab**: quota editor form (see 10-D)
- [ ] **Settings tab**: tenant metadata editor

#### `TenantDetail.razor.cs`
- [ ] `[Parameter] public string TenantId { get; set; } = ""`
- [ ] `OnParametersSetAsync` → dispatch `LoadTenantDetailAction(TenantId)`
- [ ] `ActiveTab { get; set; } = 0` — synced with URL hash
- [ ] Exposes `CurrentTenant` from `TenantState`

---

### 10-C — Create / Edit Tenant Dialog

**Folder**: `Components/Pages/Tenant/`

#### `CreateTenantDialog.razor`
- [ ] `MudDialog` with `TitleContent` "Create Tenant" / "Edit Tenant"
- [ ] Fields:
  - Tenant Name (`MudTextField`, required, pattern `[a-z0-9\-]+`)
  - Display Name (`MudTextField`)
  - Description (`MudTextField` multiline)
  - Namespace Prefix (`MudTextField`, auto-derived from name)
  - Initial Quota Preset (`MudSelect`: Small 200MB / Medium 1GB / Large 5GB / Custom)
- [ ] Validation summary
- [ ] `[Cancel]` / `[Create]` buttons
- [ ] On submit: dispatch `CreateTenantCommand` or `UpdateTenantCommand`

#### `CreateTenantDialog.razor.cs`
- [ ] `[CascadingParameter] MudDialogInstance MudDialog { get; set; } = null!`
- [ ] `[Parameter] public TenantViewModel? EditingTenant { get; set; }` — null = create mode
- [ ] `CreateTenantModel Model { get; set; } = new()`
- [ ] `bool IsEditMode => EditingTenant is not null`
- [ ] Auto-derive `NamespacePrefix` from name on input
- [ ] `Submit()` → validate, dispatch, close dialog

---

### 10-D — Quota Editor Component

**Folder**: `Components/Shared/Tenant/`

#### `TenantQuotaEditor.razor`
- [ ] `[Parameter] public TenantQuotaViewModel Quota { get; set; } = new()`
- [ ] `[Parameter] public EventCallback<TenantQuotaViewModel> QuotaChanged { get; set; }`
- [ ] Visual quota bars (Storage, Throughput In, Throughput Out, Topics, Groups)
- [ ] Inline edit: `MudSlider` or `MudNumericField` for each limit
- [ ] Preset buttons: Small / Medium / Large / Unlimited
- [ ] `[Save Quotas]` → dispatch `UpdateTenantQuotaCommand`

#### `TenantQuotaEditor.razor.cs`  
- [ ] `LocalQuota` — copy of `Quota` for local editing without immediate dispatch
- [ ] `ApplyPreset(QuotaPreset preset)` — sets all values from enum preset
- [ ] `SaveQuotas()` → validate, invoke `QuotaChanged`, dispatch command

---

### 10-E — Tenant Isolation View Component

**Folder**: `Components/Shared/Tenant/`

#### `TenantIsolationMap.razor`
- [ ] Visual diagram showing tenant → topics → partitions tree
- [ ] `[Parameter] public string TenantId { get; set; } = ""`
- [ ] `MudTreeView` or custom SVG/HTML tree
- [ ] Highlight shared vs. exclusive resources
- [ ] Color-code by health (green/yellow/red)

#### `TenantIsolationMap.razor.cs`
- [ ] Loads isolation data from `TenantState.IsolationMap[TenantId]`
- [ ] Dispatch `LoadTenantIsolationAction` on init

---

### 10-F — Tenant Migration Dialog

**Folder**: `Components/Pages/Tenant/`

#### `TenantMigrateDialog.razor`
- [ ] `MudDialog` — migrate tenant data to another storage backend or namespace
- [ ] Source: read-only label (current tenant)
- [ ] Destination Namespace: `MudTextField`
- [ ] Storage Backend: `MudSelect` from available providers
- [ ] Warning box: "This operation will re-route all new messages. Existing messages are not moved automatically."
- [ ] Dry-run checkbox
- [ ] `[Cancel]` / `[Start Migration]`

#### `TenantMigrateDialog.razor.cs`
- [ ] `[Parameter] public string TenantId { get; set; } = ""`
- [ ] `MigrationRequest Model { get; set; } = new()`
- [ ] `StartMigration()` → dispatch `MigrateTenantCommand`

---

### 10-G — API Endpoints (ApiService)

**Folder**: `Endpoints/` in `Beep.StreamingEvents.Web.ApiService`

#### `TenantEndpoints.cs` (partial — static extension)
- [ ] `GET    /api/tenants`              → `admin.ListTenantsAsync(ct)`
- [ ] `GET    /api/tenants/{id}`         → `admin.GetTenantAsync(id, ct)`
- [ ] `POST   /api/tenants`              → `admin.CreateTenantAsync(dto, ct)`
- [ ] `PUT    /api/tenants/{id}`         → `admin.UpdateTenantAsync(dto, ct)`
- [ ] `DELETE /api/tenants/{id}`         → `admin.DeleteTenantAsync(id, ct)`
- [ ] `PATCH  /api/tenants/{id}/suspend` → `admin.SuspendTenantAsync(id, ct)`
- [ ] `PATCH  /api/tenants/{id}/activate`→ `admin.ActivateTenantAsync(id, ct)`
- [ ] `PATCH  /api/tenants/{id}/retire`  → `admin.RetireTenantAsync(id, ct)`
- [ ] `GET    /api/tenants/{id}/quota`   → `admin.GetTenantQuotaAsync(id, ct)`
- [ ] `PUT    /api/tenants/{id}/quota`   → `admin.UpdateTenantQuotaAsync(id, dto, ct)`
- [ ] All endpoints return `OperationResult<T>` from core

---

### ~~10-H — CQRS Handlers~~ (REMOVED — R3)

> **R3 change**: No CQRS/MediatR. Endpoints in `TenantEndpoints.cs` call
> `IStreamingAdminService` methods directly (see Phase 02). All command/query handler
> files are eliminated.

---

### 10-I — Fluxor State (Web.Web)

**Folder**: `Store/Tenant/` in `Beep.StreamingEvents.Web.Web`

#### `TenantState.cs`
- [ ] `record TenantState(ImmutableList<TenantViewModel> Tenants, TenantDetailViewModel? Detail, TenantIsolationViewModel? IsolationMap, bool IsLoading, string? Error, string SearchTerm)`
- [ ] `TenantFeature.cs` — initial state

#### `TenantActions.cs` (one file, multiple record types)
- [ ] `LoadTenantsAction`, `LoadTenantsSuccessAction`, `LoadTenantsFailureAction`
- [ ] `LoadTenantDetailAction`, `LoadTenantDetailSuccessAction`, `LoadTenantDetailFailureAction`
- [ ] `LoadTenantIsolationAction`, `LoadTenantIsolationSuccessAction`
- [ ] `CreateTenantAction`, `UpdateTenantAction`, `DeleteTenantAction`
- [ ] `SuspendTenantAction`, `ActivateTenantAction`, `RetireTenantAction`
- [ ] `UpdateTenantQuotaAction`, `MigrateTenantAction`
- [ ] `SetTenantSearchTermAction`

#### `TenantReducers.cs`
- [ ] Handle all actions → pure reducer functions (no side effects)

#### `TenantEffects.cs`
- [ ] All async `[EffectMethod]` calling `ITenantApiClient`

#### `ITenantApiClient.cs` + `TenantApiClient.cs`
- [ ] Typed `HttpClient` wrapper matching all `/api/tenants/...` endpoints
- [ ] Returns `ApiResult<T>` for all operations

---

### 10-J — Domain Models (Web.Web — form models only)

> **R3 change**: All data-transfer types (`TenantDto`, `TenantCreateDto`, `TenantUpdateDto`,
> `TenantQuotaDto`) exist in core at `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`.
> Only create **web-only form models** for Blazor form binding.

**Folder**: `Models/Tenant/` in `Beep.StreamingEvents.Web.Web`

#### `TenantCreateFormModel.cs`
- [ ] Wraps `TenantCreateDto` fields for form validation
- [ ] `Name` (required, regex `[a-z0-9\-]+`), `DisplayName`, `Description`, `NamespacePrefix`, `QuotaPreset`

#### `TenantQuotaFormModel.cs`
- [ ] Form model for quota editor — maps to/from `TenantQuotaDto`
- [ ] `MaxStorageBytes`, `MaxThroughputIn`, `MaxThroughputOut`, `MaxTopics`, `MaxConsumerGroups`

#### `TenantMigrationFormModel.cs`
- [ ] `DestinationNamespace`, `StorageBackend`, `DryRun` (bool)

#### `CreateTenantModel.cs` + `UpdateTenantModel.cs` + `MigrationRequest.cs`

---

## Verification Criteria

- [ ] Tenant list loads from API with correct quota usage bars
- [ ] Create tenant validates name pattern and namespacePrefix uniqueness
- [ ] Quota presets fill all fields correctly
- [ ] Suspend/Resume toggles status chip without page reload
- [ ] Delete is blocked (400/409) when tenant has active topics
- [ ] Tenant detail tabs all load correct scoped data
- [ ] Migration dialog dispatches command and shows progress feedback
- [ ] All `async` methods accept and propagate `CancellationToken`
- [ ] One class per file across all new files
- [ ] Partial class code-behind for every `.razor` page

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/Tenant/
    TenantList.razor
    TenantList.razor.cs
    TenantDetail.razor
    TenantDetail.razor.cs
    CreateTenantDialog.razor
    CreateTenantDialog.razor.cs
    TenantMigrateDialog.razor
    TenantMigrateDialog.razor.cs
  Components/Shared/Tenant/
    TenantQuotaEditor.razor
    TenantQuotaEditor.razor.cs
    TenantIsolationMap.razor
    TenantIsolationMap.razor.cs
  Store/Tenant/
    TenantState.cs
    TenantFeature.cs
    TenantActions.cs
    TenantReducers.cs
    TenantEffects.cs
    ITenantApiClient.cs
    TenantApiClient.cs
  Models/Tenant/
    TenantViewModel.cs
    TenantDetailViewModel.cs
    TenantQuotaViewModel.cs
    TenantIsolationViewModel.cs
    CreateTenantModel.cs
    UpdateTenantModel.cs
    MigrationRequest.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    TenantEndpoints.cs
  CQRS/Tenant/
    Queries/
      GetTenantsQuery.cs
      GetTenantsQueryHandler.cs
      GetTenantDetailQuery.cs
      GetTenantDetailQueryHandler.cs
      GetTenantIsolationQuery.cs
      GetTenantIsolationQueryHandler.cs
    Commands/
      CreateTenantCommand.cs
      CreateTenantCommandHandler.cs
      UpdateTenantCommand.cs
      UpdateTenantCommandHandler.cs
      DeleteTenantCommand.cs
      DeleteTenantCommandHandler.cs
      SuspendTenantCommand.cs
      SuspendTenantCommandHandler.cs
      ResumeTenantCommand.cs
      ResumeTenantCommandHandler.cs
      UpdateTenantQuotaCommand.cs
      UpdateTenantQuotaCommandHandler.cs
      MigrateTenantCommand.cs
      MigrateTenantCommandHandler.cs
```

---

*← [Phase 09 — Schema Registry](Phase-09-SchemaRegistry.md) | [Phase 11 — Observability](Phase-11-Observability.md) →*
