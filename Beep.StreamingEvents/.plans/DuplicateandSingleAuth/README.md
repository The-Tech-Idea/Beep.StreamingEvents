# Duplicate Reduction and Single-Auth Alignment

**Scope:** Core `Beep.StreamingEvents` project — config subsystem, provider bootstrap, coordinator/engine boundary, and security primitives.  
**Baseline date:** 2026-04-08  
**Status tracker:** [todo-tracker.md](todo-tracker.md)

---

## Why this plan exists

A full source-level review of the following files revealed 10 concrete duplication or redundancy findings:

- `BeepStreamConfigFile.cs` / `.Json.cs` / `.Legacy.cs`
- `BeepStreamHostConfiguration.cs`
- `BeepStreaming.cs`
- `BeepStreamingOptions.cs`
- `BeepStreamRuntimeFactory.cs`
- `IBeepStreamProviderFactory.cs`
- `IConsumerOffsetStore.cs` / `IStreamEndpoint.cs`
- `Coordinator/EventStreamingCoordinator.*`
- `Engine/ConsumerGroupCoordinator.cs` / `ClusterController.cs`
- `Security/StreamAuthMiddleware.cs` / `OidcTokenValidator.cs`

---

## Principles (apply to every phase)

- **Partial classes:** New concerns get new files named `{Type}.{Concern}.cs`. Never add unrelated code to an existing partial.
- **One class, one concern per file:** A partial file owns one responsibility.
- **Behavior-preserving by default:** Any refactor that changes observable behavior requires an explicit "Intentional Behavior Change" section in the phase doc and regression tests BEFORE merging.
- **Canonical owner:** Every duplicate gets one owning type after the phase; all call sites forward.
- **No layering violations:** Config model types must not call bootstrap static classes (`BeepStreaming`).
- **Clean Code:** No comments narrating what code does; only explain non-obvious intent or constraints.

---

## Deliverables

| File | Purpose |
|------|---------|
| [Phase-00-Baseline-Inventory.md](Phase-00-Baseline-Inventory.md) | Full duplication matrix with 10 findings, canonical owners, target phases |
| [Phase-01-Provider-Normalization.md](Phase-01-Provider-Normalization.md) | Centralized `NormalizeProviderName`; layering fix in `Validate()` |
| [Phase-02-Config-File-IO.md](Phase-02-Config-File-IO.md) | Shared file path validation helper; consistent `Path.GetFullPath` |
| [Phase-03-Key-Registry.md](Phase-03-Key-Registry.md) | Unify `JsonFriendlyKeys` / `NodeRecordStructuredKeys` / `KnownBindings` |
| [Phase-04-Bootstrap-Clarity.md](Phase-04-Bootstrap-Clarity.md) | Bootstrap mental model; obsolete legacy coordinator constructor |
| [Phase-05-Offset-Checkpoint-Contracts.md](Phase-05-Offset-Checkpoint-Contracts.md) | Document `IConsumerOffsetStore` vs `ICheckpointStore` boundary |
| [Phase-06-Coordinator-Engine-Boundary.md](Phase-06-Coordinator-Engine-Boundary.md) | Extract `InProcessStreamTransaction`; boundary map |
| [Phase-07-Auth-Alignment.md](Phase-07-Auth-Alignment.md) | Stream vs admin auth surface; `OidcTokenValidator` `HttpClient` fix |

---

## Phase dependency order

```
00 (baseline)
  └── 01 (normalization)  ← fix layering before anything else references it
        └── 02 (IO dedup) ← config helpers before key registry
              └── 03 (key registry)
                    └── 04 (bootstrap clarity)
05 (offset/checkpoint docs)  ── can run parallel with 04
06 (coordinator/engine boundary) ── can run parallel with 04-05
07 (auth alignment)  ── run last; depends on 06 context
```

---

## Phase template

Every `Phase-XX-*.md` doc must contain:

1. **Objective** — one paragraph
2. **In scope / Out of scope** — bullets
3. **Prerequisites** — prior phases that must be complete
4. **Target files** — table: path, change type (doc / refactor / test), risk (L/M/H)
5. **Implementation checklist** — ordered, checkable `- [ ]` tasks
6. **Intentional behavior changes** (if any)
7. **Verification** — exact `dotnet` commands
8. **Rollback** — what to revert if verification fails
9. **Follow-ups** — deferred items

---

## Global verification commands

```bash
# Core build
dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj

# Full test run
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj

# Config regression only (phases 01-03)
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj --filter "FullyQualifiedName~ConfigurationCentralizationRegressionTest"

# Web build (phase 07)
dotnet build Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.ApiService/Beep.StreamingEvents.Web.ApiService.csproj
```

---

## KEY-REGISTRY update procedure (Option B fallback)

When adding a new canonical config key, update **all three** of these in the same PR:

1. `JsonFriendlyKeys` in `BeepStreamConfigFile.Json.cs` (if it should appear as a top-level JSON field)
2. `NodeRecordStructuredKeys` in `BeepStreamConfigFile.Json.cs` (if it maps to a structured `NodeConfigRecord` field)
3. `KnownBindings` in `BeepStreamHostConfiguration.cs` (always — every new key needs host aliases)

The integration test `KeyRegistry_CoreKeySetConsistency` will catch drift after Phase-03.
