# Beep Streaming - Build and Packaging Notes

## Purpose

This guide captures the Phase 01 build and packaging rules for the repository so local development and CI behave the same way.

## Build Defaults

- Versions come from `VERSION` when provided, otherwise the repo falls back to `0.0.0`.
- Nullable is enabled by default from `Directory.Build.props` unless a project explicitly overrides it.
- Local artifact mirror copies are disabled by default through `EnableLocalArtifactCopies=false`.

## Local Artifact Copy Behavior

Some package projects previously copied build output to machine-local folders outside the repository.
That behavior is now opt-in.

Use it only when you intentionally need the historical local mirrors:

```powershell
dotnet build Beep.StreamingEvents.sln -p:EnableLocalArtifactCopies=true
```

## Clean Build Guidance

If a build fails with a locked DLL, especially after running the console app or other long-lived processes:

1. Stop running `dotnet`, `beep-stream`, or PowerShell sessions holding files in `bin/` or `obj/`.
2. Run:

```powershell
dotnet clean Beep.StreamingEvents.sln
dotnet build Beep.StreamingEvents.sln -c Release
```

3. If the lock persists, delete the affected `bin/` and `obj/` folders after stopping the owning process.

## Pack Validation

CI validates packages explicitly with:

```powershell
./scripts/validate-core.ps1 -Step Pack -PackagesDirectory ./packages
```

The core NuGet icon now lives inside the repository so pack no longer depends on sibling folders on one machine.

## Current CI Scope

Phase 01 CI is intentionally scoped to the core streaming package set plus the regression test project.
The console and examples projects currently have independent compile drift and should be repaired in their own phases instead of blocking core package validation.