# Phase 09 — Schema Registry

> **Goal**: Schema list, register new schema, view/edit schema content, compatibility check and evolution diff view.  
> **Reference**: Confluent Schema Registry UI / Karapace UI.  
> **Depends on**: Phase 03 (Schema store), Phase 04 (shared components).

---

## R3 Alignment Notes

- **DTOs from core**: `SchemaDto`, `SchemaValidationResultDto`, `SchemaRegisterDto`, `SchemaCompatibilityDto`
- **Form models**: `SchemaRegisterFormModel` in `Web.Web/Models/ViewModels/` maps to core `SchemaRegisterDto`
- **New admin methods**: `CheckCompatibilityAsync` returns `SchemaCompatibilityDto` with breaking changes list
- **SignalR push**: `SchemaCompatAlertViewModel` from Web.Contracts for real-time schema compat alerts (Phase 15)
## UI Wireframe

```
Schema Registry
─────────────────────────────────────────
🔍 Search schemas...    Format: [All ▼]
─────────────────────────────────────────
Subject          Versions  Format    Compat
order-value      3         JSON      BACKWARD
payment-key      1         JSON      NONE
event-envelope   2         JSON      FULL

─── Schema Detail: order-value ────────────
[v3 ▼]  [Validate] [Check Compat]  [Register New Version]

{
  "$schema": "http://json-schema.org/draft-07/schema",
  "title": "Order",
  ...
}

Compatibility: BACKWARD
Registered: 2026-03-20 by system
```

---

## TODO Checklist

### 09-A — Schema List Page

**Folder**: `Components/Pages/Schema/`

#### `SchemaList.razor`
- [ ] `@page "/schemas"`
- [ ] `MudTable` columns: Subject (link), Version Count, Format (chip), Compatibility Level, Actions
- [ ] Format filter: All / JSON / Avro / Protobuf
- [ ] `[+ Register]` button → `RegisterSchemaDialog`
- [ ] Row click → navigate `/schemas/{subject}`

#### `SchemaList.razor.cs`
- [ ] `IState<SchemaState>`, `IDispatcher`
- [ ] `OnInitialized` → `LoadSchemasAction`
- [ ] `string FormatFilter { get; set; } = "All"`
- [ ] Computed `FilteredSchemas`

### 09-B — Schema Detail Page

**Folder**: `Components/Pages/Schema/`

#### `SchemaDetail.razor`
- [ ] `@page "/schemas/{Subject}"`
- [ ] Version selector dropdown (all registered versions)
- [ ] Schema content viewer (`MessageValueViewer` — JSON mode)
- [ ] Metadata: registered at, compatibility, schema ID
- [ ] Action buttons: `[Validate Sample]`, `[Check Compat]`, `[Register New Version]`, `[Delete Schema]`
- [ ] Version diff toggle: compare current vs. previous version side by side

#### `SchemaDetail.razor.cs`
- [ ] `[Parameter] public string Subject { get; set; } = ""`
- [ ] `int SelectedVersion { get; set; }` — synced to dropdown
- [ ] `OnParametersSet` → `LoadSchemaDetailAction(Subject)`
- [ ] `OpenValidateDialog` → `ValidateSchemaDialog`
- [ ] `OpenCompatDialog` → `CheckCompatibilityDialog`

### 09-C — Register Schema Dialog

**Folder**: `Components/Pages/Schema/`

#### `RegisterSchemaDialog.razor`
- [ ] `MudDialog`
- [ ] Fields: Subject, Format (radio: JSON / Avro / Protobuf), Compatibility Level (select), Schema Content (textarea with syntax hint)
- [ ] `[Validate Syntax]` inline button → calls validate API before submit
- [ ] Submit → `RegisterSchemaAction(viewModel)`

#### `RegisterSchemaDialog.razor.cs`
- [ ] `SchemaRegisterViewModel Model { get; set; } = new()`
- [ ] `SchemaValidationResultDto? ValidationResult { get; set; }` — shown inline
- [ ] `bool IsValidating { get; set; }`

### 09-D — Validate Schema Dialog

**Folder**: `Components/Pages/Schema/`

#### `ValidateSchemaDialog.razor`
- [ ] Input sample JSON / message payload against the registered schema
- [ ] Shows per-field validation errors if invalid

#### `ValidateSchemaDialog.razor.cs`
- [ ] `[Parameter] public SchemaDto Schema { get; set; } = default!`
- [ ] `string SamplePayload { get; set; } = ""`
- [ ] `ValidateSample()` dispatches `ValidateSchemaAction(Schema.Subject, Schema.Version, SamplePayload)`

### 09-E — Compatibility Checker Dialog

**Folder**: `Components/Pages/Schema/`

#### `CheckCompatibilityDialog.razor`
- [ ] Input: new schema content to check against the current registered version
- [ ] Shows: Compatible / Incompatible + list of breaking changes
- [ ] Does **not** register the schema — check only

### 09-F — Schema Diff Component

**Folder**: `Components/Shared/`

#### `SchemaDiffView.razor`
- [ ] Inputs: `string Left`, `string Right`, `string LeftLabel`, `string RightLabel`
- [ ] Simple side-by-side display using two `pre` blocks in a `MudGrid`
- [ ] Line-level + / - diff highlighting via CSS (no external diff library needed)

### 09-G — Fluxor Actions

- [ ] `LoadSchemasAction`
- [ ] `LoadSchemasSuccessAction(IReadOnlyList<SchemaDto> Schemas)`
- [ ] `LoadSchemaDetailAction(string Subject, int? Version = null)`
- [ ] `LoadSchemaDetailSuccessAction(IReadOnlyList<SchemaDto> Versions)`
- [ ] `RegisterSchemaAction(SchemaRegisterViewModel Model)`
- [ ] `RegisterSchemaSuccessAction(SchemaDto Schema)`
- [ ] `DeleteSchemaAction(string Subject)`
- [ ] `DeleteSchemaSuccessAction(string Subject)`
- [ ] `ValidateSchemaAction(string Subject, int Version, string Payload)`
- [ ] `ValidateSchemaSuccessAction(SchemaValidationResultDto Result)`

---

## Target File List

| File | Action |
|------|--------|
| `Pages/Schema/SchemaList.razor` | Create |
| `Pages/Schema/SchemaList.razor.cs` | Create |
| `Pages/Schema/SchemaDetail.razor` | Create |
| `Pages/Schema/SchemaDetail.razor.cs` | Create |
| `Pages/Schema/RegisterSchemaDialog.razor` | Create |
| `Pages/Schema/RegisterSchemaDialog.razor.cs` | Create |
| `Pages/Schema/ValidateSchemaDialog.razor` | Create |
| `Pages/Schema/ValidateSchemaDialog.razor.cs` | Create |
| `Pages/Schema/CheckCompatibilityDialog.razor` | Create |
| `Components/Shared/SchemaDiffView.razor` | Create |
| `Store/Schema/*` (4 files) | Create |

---

## Verification Criteria

1. `/schemas` renders schema list
2. Format filter reduces visible schemas
3. `/schemas/{subject}` loads detail with version selector
4. Register dialog allows syntax validate before submit
5. `SchemaDiffView` renders two panes side by side
6. Delete shows confirmation dialog
7. Compatibility level chip coloured: BACKWARD=blue, FULL=green, NONE=grey
