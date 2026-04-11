# TODO Tracker — Duplicate Reduction and Single-Auth Alignment

**Scope:** `Beep.StreamingEvents` core — config, normalization, bootstrap, coordinator/engine boundary, auth  
**Baseline date:** 2026-04-08  
**README:** [README.md](README.md)  
**Master tracker:** [../../MASTER-TODO-TRACKER.md](../../MASTER-TODO-TRACKER.md)

---

## Phase summary table

| Phase | Doc | Items | Done | Status |
|-------|-----|-------|------|--------|
| 00 — Baseline Inventory | [Phase-00-Baseline-Inventory.md](Phase-00-Baseline-Inventory.md) | 5 | 5 | ✅ Complete |
| 01 — Provider Normalization | [Phase-01-Provider-Normalization.md](Phase-01-Provider-Normalization.md) | 8 | 8 | ✅ Complete |
| 02 — Config File IO | [Phase-02-Config-File-IO.md](Phase-02-Config-File-IO.md) | 10 | 10 | ✅ Complete |
| 03 — Key Registry | [Phase-03-Key-Registry.md](Phase-03-Key-Registry.md) | 10 | 10 | ✅ Complete |
| 04 — Bootstrap Clarity | [Phase-04-Bootstrap-Clarity.md](Phase-04-Bootstrap-Clarity.md) | 8 | 8 | ✅ Complete |
| 05 — Offset/Checkpoint Contracts | [Phase-05-Offset-Checkpoint-Contracts.md](Phase-05-Offset-Checkpoint-Contracts.md) | 5 | 5 | ✅ Complete |
| 06 — Coordinator/Engine Boundary | [Phase-06-Coordinator-Engine-Boundary.md](Phase-06-Coordinator-Engine-Boundary.md) | 8 | 8 | ✅ Complete |
| 07 — Auth Alignment | [Phase-07-Auth-Alignment.md](Phase-07-Auth-Alignment.md) | 9 | 9 | ✅ Complete |

---

## Phase 00 — Baseline Inventory ✅

- [x] Create folder `Beep.StreamingEvents/.plans/DuplicateandSingleAuth/`
- [x] Write `README.md`: scope, principles, folder map, phase dependency order
- [x] Write `Phase-00-Baseline-Inventory.md`: 10 findings with canonical owner and target phase
- [x] Write per-phase documents (Phases 01–07)
- [x] Write this `todo-tracker.md`

---

## Phase 01 — Provider Normalization ⬜

- [x] Create `Beep.StreamingEvents/BeepStreamConfigFile.ProviderNames.cs`
- [x] Migrate `BeepStreaming.cs` line 346: delegate to `NormalizeProviderNameForRegistry`
- [x] Migrate `BeepStreamConfigFile.cs` lines 152 and 227: replace `BeepStreaming.NormalizeProviderName` with `NormalizeProviderNameForConfig`
- [x] Migrate `BeepStreamConfigFile.Json.cs` line 210: delegate public method to `NormalizeProviderNameForConfig`
- [x] Decide `[Obsolete]` on public `BeepStreamConfigFile.NormalizeProviderName` (grep for external callers first)
- [x] Create `ProviderNormalizationTests.cs` with xUnit `[Theory]` covering the full alias matrix
- [x] `dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj` — zero errors
- [x] `dotnet test` — all green

---

## Phase 02 — Config File IO ⬜

- [x] Create `Beep.StreamingEvents/BeepStreamConfigFile.IO.cs` with `ResolveReadPath`, `ReadConfigText`, `ReadConfigTextAsync`
- [x] Migrate `BeepStreamConfigFile.cs` `Load` (line 38) → `ReadConfigText`
- [x] Migrate `BeepStreamConfigFile.cs` `LoadAsync` (line 47) → `ReadConfigTextAsync`
- [x] Migrate `BeepStreamConfigFile.Json.cs` `LoadJson` (line 227) → `ReadConfigText`
- [x] Migrate `BeepStreamConfigFile.Json.cs` `LoadJsonAsync` (line 237) → `ReadConfigTextAsync`
- [x] Migrate `BeepStreamConfigFile.Legacy.cs` `LoadJsonWithDiagnostics` (line 21) → `ReadConfigText`
- [x] Migrate `BeepStreamConfigFile.Legacy.cs` `LoadJsonWithDiagnosticsAsync` (line 32) → `ReadConfigTextAsync`
- [x] (Optional) Refactor `ParseJsonWithDiagnostics` for single JSON parse
- [x] Create `ConfigFileIOTests.cs` with 5 test cases (null path, missing file, absolute path in exception)
- [x] `dotnet build` — zero errors; `dotnet test` — all green

---

## Phase 03 — Key Registry ⬜

- [x] Audit `JsonFriendlyKeys` (17 entries) — map every key to a `ConfigKeyDef` row
- [x] Audit `NodeRecordStructuredKeys` (15 entries) — map every key to a `ConfigKeyDef` row
- [x] Audit `KnownBindings` (35 records) — map every canonical key and aliases to `ConfigKeyDef` rows
- [x] Document previously undocumented drift (keys in one set but not others)
- [x] Create `Beep.StreamingEvents/BeepStreamConfigFile.Keys.cs` with complete `AllKeys` array
- [x] Update `BeepStreamConfigFile.Json.cs`: replace `HashSet<string>` field initialisers with computed sets
- [x] Update `BeepStreamHostConfiguration.cs`: derive `KnownBindings` from `AllKeys`
- [x] Verify `ToJson()` / `ToNodeConfigRecord()` / `FromNodeConfigRecord()` produce identical output
- [x] Create `KeyRegistryTests.cs` with 5 consistency tests
- [x] `dotnet build` — zero errors; config regression + KeyRegistry tests green

---

## Phase 04 — Bootstrap Clarity ⬜

- [x] Add class-level XML doc to `BeepStreaming.cs`
- [x] Add class-level XML doc to `BeepStreamingOptions.cs`
- [x] Add class-level XML doc to `BeepStreamRuntimeFactory.cs`
- [x] Add method-level XML doc to `BeepStreaming.CreateSingleNode`
- [x] Grep `new EventStreamingCoordinator(broker, serializer,` — list every call site
- [x] Migrate each call site to `new BeepStreamRuntimeServices(...)` + primary constructor
- [x] **Delete** secondary constructor from `EventStreamingCoordinator.cs` lines 154–178
- [x] (Optional) Add `BeepStreaming.CreateRuntime(BeepStreamConfigFile, string?)` one-liner
- [x] `dotnet build` — zero errors
- [x] `dotnet test` — all green

---

## Phase 05 — Offset / Checkpoint Contracts ⬜

- [x] Locate `ICheckpointStore` definition file (grep)
- [x] Add XML doc to `IConsumerOffsetStore.cs`
- [x] Add XML doc to `ICheckpointStore` definition
- [x] Add XML doc to `Storage/StorageBackedOffsetStore.cs`
- [x] Create `Beep.StreamingEvents/Docs/` directory
- [x] Write `Beep.StreamingEvents/Docs/ConsumerPositionContracts.md`

---

## Phase 06 — Coordinator / Engine Boundary ⬜

- [x] Read `EventStreamingCoordinator.Transaction.cs` lines 169–198 to confirm nested class body
- [x] Create `Beep.StreamingEvents/Coordinator/InProcessStreamTransaction.cs`
- [x] Remove nested class from `Transaction.cs`
- [x] Verify `Transaction.cs` compiles with `InProcessStreamTransaction` as sibling internal type
- [x] Run `grep ThrowIfNotRunning` — confirm declaration location; move to `Lifecycle.cs` if needed
- [x] Add XML doc to `CoordinatorLeaderResource` const
- [x] Add XML doc to `ControllerResourceName` const
- [x] `dotnet build` — zero errors; `dotnet test` — all green

---

## Phase 07 — Auth Alignment ⬜

- [x] Read `StreamingAdminSecurityService.cs` and Web startup auth registration
- [x] Complete auth surface comparison table in Phase-07 doc
- [x] Choose Option A / B / C — write recommendation section
- [x] (If Option A/C) Implement shared config adapter + unit test
- [x] Fix `OidcTokenValidator` `HttpClient` injection
- [x] Confirm `StreamAuthMiddleware.RequireAuthenticated` remains `true`
- [x] Write threat model note in Phase-07 doc
- [x] `dotnet build` — full solution; zero errors
- [x] `dotnet test` + Web build — all green

---

## Latest validated slice log

| Date | Phase | `dotnet build` | Test count | Notes |
|------|-------|----------------|------------|-------|
| 2026-04-08 | 00 | N/A (docs only) | N/A | Baseline inventory complete; all phase docs written |
| 2026-04-08 | 07 | N/A (docs + refactor) | N/A | Phases 05-07 complete: ICheckpointStore/IConsumerOffsetStore docs, InProcessStreamTransaction extracted, ThrowIfNotRunning moved to Lifecycle, auth alignment documented |
