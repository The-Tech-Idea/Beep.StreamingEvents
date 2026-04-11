# Host Configuration and Usability Plan

**Date**: 2026-04-07
**Scope**: Host configuration, persistence ownership, console UX, web admin UX, service-shape consistency, and guided beginner flows
**Fits under**: Core Phase 02 reliability hardening, Core Phase 03 architecture cleanup, Console wizard/config work, and Web admin setup work

---

## Goal

Make configuration handling predictable and persistent across the console and web surfaces, while introducing a friendlier and more consistent service layer plus a simpler guided experience for non-expert users.

This work is needed because the repo already has a strong shared host bootstrap entry point in `BeepStreamHostConfiguration`, but the console and web projects persist and edit configuration through multiple reduced or incompatible shapes. That creates hidden precedence problems, partial round-trips, and a high cognitive load for users who are not already familiar with the internal storage/provider model.

---

## Verified Findings

1. The shared read path is already centralized: both the console host and the web API node runtime build `BeepStreamConfigFile` through `BeepStreamHostConfiguration.Create(...)`.
2. The console wizard writes `beep-node.json` through `NodeConfigWriter`, but it models storage as `storage.{provider}.connectionString` for every provider and does not emit the file-provider `dataDir` shape that `BeepStreamHostConfiguration` expects.
3. The console also has direct write paths that bypass the wizard schema: `NodeConfigSetCommand` patches raw JSON keys in `~/.beep/beep-node.json`, while `StorageSwitchCommand` writes colon-delimited keys directly into the same file.
4. Console persistence targets are inconsistent. The wizard defaults to `./beep-node.json`, while `node config set` and `storage switch` always write to `~/.beep/beep-node.json`. Because the host loads current-directory config first and user-home config later, the user-home file silently wins if both exist.
5. The web API runtime is created once at startup from `builder.Configuration` and `BeepStreamHostConfiguration.Create(...)`, so the local web node runtime configuration is owned by appsettings/environment input, not by the admin setup workflow.
6. The web admin setup workflow persists admin-persistence and auth state only. It does not configure the streaming node runtime, the provider-backed runtime surface, or the local API node storage/runtime profile.
7. The web node-registration persistence model is intentionally smaller than the real runtime config surface. `NodeConfigRecord` captures role, port, one storage setting, cluster seeds, replication factor, and an `Extra` bag, but the current `RecordToConfigFile(...)` conversion only reconstructs a reduced subset.
8. The web node repository can switch between SQLite and JSON for node registration, but `IAdminDbContext` is currently wired only to `SqliteAdminDbContext`, so admin setup persistence and auth persistence are not actually pluggable the same way the code comments suggest.
9. The core services layer is useful but not consistent for operator-facing use. Return shapes vary across `Task<bool>`, statistics records, progress callbacks, raw dictionaries, and free-form strings. That is manageable for internal callers, but it is not a simple or uniform surface for console and web UX.
10. There is no unified “simple mode” or guided profile layer that lets a non-expert choose intent such as “single-node local”, “durable local”, or “cluster starter” without knowing provider names, connection-string shapes, or tier/provider subtleties.

---

## Problem Statement

The project currently has three overlapping but different configuration stories:

- A shared runtime bootstrap model that reads a fairly rich provider/config surface.
- A console project that persists config through several incompatible write shapes.
- A web project that persists admin setup state and node-registration state separately from the live API node runtime configuration.

The result is partial correctness rather than end-to-end correctness:

- Read-time translation is stronger than write-time persistence.
- Persistence ownership is not obvious to operators.
- Reduced persistence models drop parts of the runtime/provider surface.
- Console and web onboarding flows expose implementation details too early.
- Core services are powerful but not shaped consistently for beginner-safe workflows.

---

## Phase Overview

| Phase | File | Scope |
|---|---|---|
| 00 | [Phase-00-VerifiedBaseline.md](Phase-00-VerifiedBaseline.md) | Capture the real current config/persistence model and lock terminology |
| 01 | [Phase-01-CanonicalConfigModel.md](Phase-01-CanonicalConfigModel.md) | Define one canonical writable config model and precedence contract |
| 02 | [Phase-02-ConsolePersistenceAndUX.md](Phase-02-ConsolePersistenceAndUX.md) | Align wizard, `node config`, storage switching, and daemon host behavior |
| 03 | [Phase-03-WebPersistenceAndRuntimeAlignment.md](Phase-03-WebPersistenceAndRuntimeAlignment.md) | Separate admin setup from node runtime setup and preserve the full node-config surface |
| 04 | [Phase-04-FriendlyServiceFacades.md](Phase-04-FriendlyServiceFacades.md) | Add consistent operator-facing service facades above the current raw services |
| 05 | [Phase-05-GuidedBeginnerLayer.md](Phase-05-GuidedBeginnerLayer.md) | Add simple profiles, guided flows, and non-expert defaults |
| 06 | [Phase-06-MigrationValidationAndDocs.md](Phase-06-MigrationValidationAndDocs.md) | Migrate legacy shapes safely, validate them, and document the final contract |

---

## Primary Files

- [BeepStreamHostConfiguration.cs](../../BeepStreamHostConfiguration.cs)
- [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs)
- [BeepStreamingOptions.cs](../../BeepStreamingOptions.cs)
- [PlatformHost.cs](../../../Beep.StreamingEvents.Console/PlatformHost.cs)
- [NodeConfigWriter.cs](../../../Beep.StreamingEvents.Console/Config/NodeConfigWriter.cs)
- [NodeConfigCommand.cs](../../../Beep.StreamingEvents.Console/Commands/Node/NodeConfigCommand.cs)
- [StorageSwitchCommand.cs](../../../Beep.StreamingEvents.Console/Commands/Storage/StorageSwitchCommand.cs)
- [Program.cs](../../../Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.ApiService/Program.cs)
- [AdminSetupService.cs](../../../Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.ApiService/Administration/Services/AdminSetupService.cs)
- [SqliteNodeRepository.cs](../../../Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.ApiService/Administration/Stores/SqliteNodeRepository.cs)
- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)
- [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs)
- [RegisterNodeDialog.razor.cs](../../../Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.Web/Components/Pages/Cluster/RegisterNodeDialog.razor.cs)
- [StorageMigrationService.cs](../../Services/StorageMigrationService.cs)
- [StorageBackupService.cs](../../Services/StorageBackupService.cs)
- [TenantLifecycleService.cs](../../Services/TenantLifecycleService.cs)
- [AlertManager.cs](../../Services/AlertManager.cs)

---

## Exit Criteria

- One documented canonical write model exists for node/runtime configuration.
- Console write paths all target the same schema and the same precedence-aware persistence contract.
- Web admin setup, web node registration, and the local web runtime configuration are explicitly separated and named so users understand what each flow persists.
- Web node-config persistence preserves the runtime/provider surface it claims to manage, including any extension fields.
- Operator-facing service facades expose consistent results, validation, and progress semantics.
- A simpler “guided” layer exists for non-expert users without removing the advanced low-level controls.
- Legacy config shapes are migrated or warned explicitly rather than silently winning or being partially ignored.