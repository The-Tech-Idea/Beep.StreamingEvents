# Host Configuration and Usability TODO Tracker

**Project scope**: Core host bootstrap, `Beep.StreamingEvents.Console`, `Beep.StreamingEvents.Web`, and operator-facing core services
**Planning baseline date**: 2026-04-07
**Primary reference**: [HostConfigurationUsabilityPlan.md](HostConfigurationUsabilityPlan.md)

---

## Review Snapshot

- Console config reads are centralized through `BeepStreamHostConfiguration`, and console writes now flow through `BeepStreamConfigFile` plus `INodeRuntimeProfileFacade` for the wizard, direct config edits, and storage switching.
- Wizard presets now inherit the user-level config path default, and non-home-path writes surface precedence warnings before they diverge from later console mutation commands.
- File-provider persistence is now normalized through `SetStorageProviderConfiguration(...)`, so wizard/runtime writes use the `storage.file.data.dir` shape the host translator expects.
- The web API still builds its live runtime config from appsettings/environment at startup, but it now also exposes the shared runtime-profile facade at `/api/v1/node-config` for managed node-config reads and writes.
- The web admin shell now exposes a dedicated Local Runtime page backed by that shared runtime-profile facade, so the ApiService node config is managed separately from registered remote-node records.
- The web admin setup flow persists admin/auth state, not the streaming runtime configuration.
- Web node registration and edit flows now persist the canonical `BeepStreamConfigFile` payload through the admin API instead of reconstructing only a reduced storage/cluster subset.
- Registered-node edit surfaces now explicitly warn when they preserve provider-specific or extension keys that are not editable in the quick forms.
- Node-registration persistence can be SQLite or JSON, but admin setup persistence is still wired only to SQLite.
- Operator-facing services are useful but inconsistent for UX work because they mix booleans, stats records, dictionaries, raw strings, progress callbacks, and direct domain objects.

## Latest Validated Slice

- `2026-04-08`: Foundational Phase 00/01 cleanup is now aligned with the delivered behavior instead of lagging behind it. Canonical node JSON now writes a top-level `configVersion` marker, migration diagnostics warn on missing, unreadable, or newer version markers, and the docs now explicitly capture the construction inventory, write-path inventory, canonical write contract, round-trip fidelity boundaries, and preferred-write-versus-legacy-alias rules. This slice also fixed a real precedence bug in `BeepStreamHostConfiguration.CreateEffective(...)` so file-backed `storage.provider` values are no longer overwritten by the fallback `memory` provider when there is no later host override. Focused validation passed via `runTests` on `ConfigurationCentralizationRegressionTest`, `FriendlyServiceFacadeRegressionTest`, and `PersistenceBackendParityRegressionTest` (`31/31` passing total), editor diagnostics reported no errors in the touched files, and `dotnet build` completed successfully for `Beep.StreamingEvents.Web.Web.csproj`.
- `2026-04-08`: The core config loader now exposes `LoadJsonWithDiagnostics(...)` so legacy node-config shapes can be migrated without silent breakage. The loader now maps the old file-provider `storage.file.connectionString` shape into canonical `storage.file.data.dir`, reports legacy alias usage inside the JSON `properties` bag, and the shared runtime-profile facade plus console `node config show` / `node status` surfaces now show those migration/preference warnings directly to operators. Older `NodeConfigRecord` file-provider rows that still carry their path in `StorageConnectionString` now also round-trip back into canonical `storage.file.data.dir` so reduced persisted node records from earlier web/admin flows are repaired on load instead of losing their file path. Documentation now includes a dedicated `Docs/RuntimeConfigurationGuide.md` covering ownership boundaries, precedence, starter-profile usage, advanced handoff, and troubleshooting for shadowed config changes. Phase 06 validation now also includes a deterministic host-precedence merge-and-reload regression plus backend parity regressions across the real JSON and SQLite persistence pairs (`JsonFileNodeRepository` / `JsonAdminDbContext` and `SqliteNodeRepository` / `SqliteAdminDbContext`). Focused validation passed via `runTests` on `ConfigurationCentralizationRegressionTest`, `FriendlyServiceFacadeRegressionTest`, and `PersistenceBackendParityRegressionTest` (`28/28` passing total), editor diagnostics reported no errors in the touched files, and the earlier `dotnet build` success for `Beep.StreamingEvents.Web.Web.csproj` still stands. Console project-wide validation remains blocked by the pre-existing unrelated Spectre command-signature compile errors outside this slice.
- `2026-04-07`: A shared guided starter-profile catalog now lives in core, with Local Quickstart, Durable Local, Small Team Cluster, and Existing Remote Cluster defaults all expressed as canonical `NodeRuntimeProfileDefinition` values. The console `init` wizard now starts from those guided intents on fresh runs, hides provider/role/http details unless advanced mode is requested, and surfaces explainability metadata in the review step. The web Local Runtime page now exposes the same starter profiles, can apply those defaults into the advanced form, and can run a dry-run preview through the existing shared runtime-profile persistence path before saving. Focused validation passed via `runTests` on `GuidedStarterProfilesRegressionTest` plus `ConfigurationCentralizationRegressionTest` (`12/12` passing total), editor diagnostics reported no errors in the touched files, and `dotnet build` succeeded for `Beep.StreamingEvents.Web.Web.csproj`. Console project-wide validation remains blocked by the pre-existing unrelated Spectre command-signature compile errors outside this slice.
- `2026-04-07`: Docker/env generation now derives from the shared canonical runtime-profile mapper instead of hand-assembling legacy env aliases. `BeepStreamConfigFile` now exports canonical `BEEP_*` nested env keys, the console compose writer rewrites container-local storage endpoints before emitting those keys, and the checked-in Dockerfile/compose examples now use the same canonical env naming convention. Focused validation passed via `dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj --filter FullyQualifiedName~ConfigurationCentralizationRegressionTest` (`12/12` passing), and editor diagnostics reported no errors in the touched core/console files. Console project-wide validation remains blocked by the pre-existing unrelated Spectre command-signature compile errors outside this slice.
- `2026-04-07`: Console `node config show` and `node status` now render effective configuration source diagnostics by inspecting the live `IConfigurationRoot` provider chain and the shared `BeepStreamHostConfiguration` binding map, including source-aware table output plus `_meta.effectiveSources` and `_meta.sourceLayers` in JSON mode. Canonical full-node-config persistence is now exposed across `INodeAdminManager`, `IStreamingAdminService`, the web admin client, and `PUT /cluster/nodes/{nodeId}/config`, and the web node create/edit flows now clone, mutate, and save full `BeepStreamConfigFile` payloads so provider-specific and extension keys are preserved. Focused validation passed via `dotnet build` on `Beep.StreamingEvents.Web.ApiService.csproj` and `Beep.StreamingEvents.Web.Web.csproj` with documentation warnings disabled, plus `dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj --filter FullyQualifiedName~ConfigurationCentralizationRegressionTest` (`10/10` passing). Console project-wide validation remains blocked by pre-existing unrelated Spectre command-signature compile errors outside this slice.
- `2026-04-07`: The web shell now includes a dedicated Local Runtime page and navigation entry that load and save the ApiService node-config file through a new `NodeRuntimeProfileHttpClient`, keeping local runtime ownership separate from registered remote-node management. The cluster node list and register/edit dialog now call out that scope boundary explicitly and warn when quick-edit forms preserve advanced persisted keys without exposing them inline. Focused validation passed via `dotnet build` on `Beep.StreamingEvents.Web.Web.csproj` and `dotnet test` on `Beep.StreamingEvents.Web.Tests` (`4/4` passing).

---

## Phase Summary

| Phase | Description | Items | Done | Status |
|---|---|---:|---:|---|
| 00 | [Verified baseline](Phase-00-VerifiedBaseline.md) | 6 | 6 | ✅ |
| 01 | [Canonical config model](Phase-01-CanonicalConfigModel.md) | 6 | 6 | ✅ |
| 02 | [Console persistence and UX](Phase-02-ConsolePersistenceAndUX.md) | 8 | 8 | ✅ |
| 03 | [Web persistence and runtime alignment](Phase-03-WebPersistenceAndRuntimeAlignment.md) | 8 | 8 | ✅ |
| 04 | [Friendly service facades](Phase-04-FriendlyServiceFacades.md) | 6 | 6 | ✅ |
| 05 | [Guided beginner layer](Phase-05-GuidedBeginnerLayer.md) | 7 | 7 | ✅ |
| 06 | [Migration, validation, and docs](Phase-06-MigrationValidationAndDocs.md) | 7 | 7 | ✅ |
| **Total** |  | **48** | **48** | **48/48** |

---

## Global Checklist

### Phase 00 - Verified Baseline

- [x] Publish a read/write/preference matrix for console and web configuration
- [x] Identify every `BeepStreamConfigFile` construction site
- [x] Identify every persisted config write path
- [x] Separate admin setup, runtime config, and node registration in naming and docs
- [x] Confirm round-trip coverage versus reduced subsets
- [x] Confirm effective precedence order and visible diagnostics

### Phase 01 - Canonical Config Model

- [x] Choose the canonical persisted node/runtime schema
- [x] Define legacy read aliases versus preferred write keys
- [x] Add a dedicated canonical config mapper/service
- [x] Add document versioning for persisted config
- [x] Preserve provider-specific extension keys losslessly
- [x] Document the canonical contract for console and web consumers

### Phase 02 - Console Persistence and UX

- [x] Replace `node config set` raw JSON patching with canonical writes
- [x] Replace `storage switch` ad hoc writes with canonical writes
- [x] Fix file-provider persistence in the wizard
- [x] Reconcile wizard output path with host precedence order
- [x] Add effective-source diagnostics to config/status commands
- [x] Add atomic writes and rollback safety for config mutations
- [x] Add provider-aware validation before persistence
- [x] Align Docker/env generation with the canonical config model

### Phase 03 - Web Persistence and Runtime Alignment

- [x] Rename and separate admin setup versus stream runtime setup flows
- [x] Decide whether the local ApiService runtime remains appsettings-only or becomes managed
- [x] Expose the shared runtime-profile facade through a web API endpoint group
- [x] Preserve the full node-config/provider surface in persisted node records
- [x] Rehydrate extension/provider fields in `RecordToConfigFile(...)`
- [x] Align node repo backend claims with actual admin DB backend registrations
- [x] Clarify UI ownership between remote nodes and the local API node
- [x] Add validation and warnings when web edits target unsupported or reduced fields

### Phase 04 - Friendly Service Facades

- [x] Define consistent facade interfaces over operator-facing services
- [x] Standardize result envelopes
- [x] Standardize progress reporting
- [x] Replace raw config dictionaries with typed request models where practical
- [x] Add validation summaries and actionable error categories
- [x] Keep advanced low-level services available behind the facade layer

Delivered slices:

- [x] Tenant lifecycle facade with typed requests, normalized results, and console integration
- [x] Storage operations facade with normalized progress mapping and console integration
- [x] Alert administration facade with validation, host wiring, and admin-service integration
- [x] Local-node runtime profile facade with typed config/profile requests, console integration, and shared host registration in console and web

### Phase 05 - Guided Beginner Layer

- [x] Define starter profiles for common deployment intents
- [x] Map profiles onto the canonical config model
- [x] Add safe defaults and progressive disclosure
- [x] Add dry-run previews for console and web guided flows
- [x] Add explainability metadata for generated settings
- [x] Add a clean handoff from guided mode to advanced mode
- [x] Validate generated configs before persistence

### Phase 06 - Migration, Validation, and Docs

- [x] Detect and warn on legacy config shapes
- [x] Add migration helpers for older console and web persisted forms
- [x] Add end-to-end round-trip and precedence tests
- [x] Add backend parity tests for JSON and SQLite persistence modes
- [x] Publish one configuration ownership and precedence guide
- [x] Publish beginner-profile documentation
- [x] Publish troubleshooting guidance for ignored or shadowed config changes