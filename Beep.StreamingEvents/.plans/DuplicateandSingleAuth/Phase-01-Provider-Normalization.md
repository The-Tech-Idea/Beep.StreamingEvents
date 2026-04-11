# Phase 01 — Canonical Provider Normalization

**Status:** Pending  
**Prerequisites:** Phase 00 complete  
**Risk:** Medium — alias table changes affect factory lookup; test coverage required before merge

---

## Objective

Replace three divergent `NormalizeProviderName` implementations with two canonical helpers in a new partial class `BeepStreamConfigFile.ProviderNames.cs`. Remove the layering violation in `BeepStreamConfigFile.Validate()` that calls back into `BeepStreaming`.

---

## In scope

- New partial `BeepStreamConfigFile.ProviderNames.cs` with `NormalizeProviderNameForConfig` and `NormalizeProviderNameForRegistry`
- Migration of all three existing call sites to the canonical helpers
- `[Obsolete]` or delegation on the public `BeepStreamConfigFile.NormalizeProviderName` method
- xUnit theory test covering the full alias matrix

## Out of scope

- `BlobObjectStoreFactory.NormalizeProviderName` — tier-specific, no aliases to merge
- Any changes to provider lookup logic beyond delegation

---

## Target files

| Path | Change type | Risk |
|------|------------|------|
| `Beep.StreamingEvents/BeepStreamConfigFile.ProviderNames.cs` | New file | L |
| `Beep.StreamingEvents/BeepStreamConfigFile.cs` | Refactor — remove `BeepStreaming.*Normalize*` calls | M |
| `Beep.StreamingEvents/BeepStreamConfigFile.Json.cs` | Refactor — delegate public method | L |
| `Beep.StreamingEvents/BeepStreaming.cs` | Refactor — delegate internal method | L |
| `Beep.StreamingEvents.Tests/…/ProviderNormalizationTests.cs` | New test file | L |

---

## Alias matrix

The new canonical implementation must produce the following outputs:

| Input | `NormalizeProviderNameForConfig` result | `NormalizeProviderNameForRegistry` result |
|-------|----------------------------------------|------------------------------------------|
| `null` | `null` | `"memory"` |
| `""` | `null` | `"memory"` |
| `"  "` | `null` | `"memory"` |
| `"In-Memory"` | `"memory"` | `"memory"` |
| `"in_memory"` | `"memory"` | `"memory"` |
| `"InMemory"` | `"memory"` | `"memory"` |
| `"inmemory"` | `"memory"` | `"memory"` |
| `"mssql"` | `"sqlserver"` | `"sqlserver"` |
| `"MSSQL"` | `"sqlserver"` | `"sqlserver"` |
| `"SQLSERVER"` | `"sqlserver"` | `"sqlserver"` |
| `"redis"` | `"redis"` | `"redis"` |
| `"Redis"` | `"redis"` | `"redis"` |
| `"file"` | `"file"` | `"file"` |
| `"litedb"` | `"litedb"` | `"litedb"` |
| `"sqlite"` | `"sqlite"` | `"sqlite"` |
| `"postgres"` | `"postgres"` | `"postgres"` |
| `"unknown-prov"` | `"unknownprov"` | `"unknownprov"` |

---

## New file: `BeepStreamConfigFile.ProviderNames.cs`

```csharp
namespace TheTechIdea.Beep.StreamandEvents;

public sealed partial class BeepStreamConfigFile
{
    /// <summary>
    /// Config semantics: null/whitespace → null; strips whitespace, hyphens, underscores;
    /// maps canonical aliases (e.g. "in-memory" → "memory", "mssql" → "sqlserver").
    /// </summary>
    internal static string? NormalizeProviderNameForConfig(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var compact = string.Concat(
            input.Trim().Where(ch => !char.IsWhiteSpace(ch) && ch != '-' && ch != '_'))
            .ToLowerInvariant();
        return ApplyProviderAliases(compact);
    }

    /// <summary>
    /// Registry semantics: null/whitespace → "memory"; all config normalization rules apply.
    /// Use at factory/bootstrap call sites that require a non-null resolved provider name.
    /// </summary>
    internal static string NormalizeProviderNameForRegistry(string? input)
        => NormalizeProviderNameForConfig(input) ?? "memory";

    private static string ApplyProviderAliases(string compact) => compact switch
    {
        "inmemory" => "memory",
        "mssql"    => "sqlserver",
        _          => compact
    };
}
```

---

## Call site migrations

| Call site | File (line) | Before | After |
|-----------|-------------|--------|-------|
| `BeepStreaming.NormalizeProviderName` | `BeepStreaming.cs:346` | own logic | `BeepStreamConfigFile.NormalizeProviderNameForRegistry(name)` |
| `BeepStreamConfigFile.NormalizeProviderName` (public) | `BeepStreamConfigFile.Json.cs:210` | own logic | delegate to `NormalizeProviderNameForConfig(input)` — keep public signature |
| `Validate()` line 152 | `BeepStreamConfigFile.cs` | `BeepStreaming.NormalizeProviderName(...)` | `NormalizeProviderNameForConfig(...)` |
| `ValidateProviderName()` line 227 | `BeepStreamConfigFile.cs` | `BeepStreaming.NormalizeProviderName(rawProviderName)` | `NormalizeProviderNameForConfig(rawProviderName)` |
| `ToNodeConfigRecord()` line 426 | `BeepStreamConfigFile.Json.cs` | calls instance `NormalizeProviderName(...)` | unchanged — already calls instance method which now delegates |
| `FromNodeConfigRecord()` line 487 | `BeepStreamConfigFile.Json.cs` | calls instance `NormalizeProviderName(...)` | unchanged |

---

## Implementation checklist

- [ ] Create `Beep.StreamingEvents/BeepStreamConfigFile.ProviderNames.cs` with the partial above
- [ ] Migrate `BeepStreaming.cs` line 346: `BeepStreaming.NormalizeProviderName` body → delegate to `BeepStreamConfigFile.NormalizeProviderNameForRegistry`
- [ ] Migrate `BeepStreamConfigFile.cs` lines 152 and 227: replace `BeepStreaming.NormalizeProviderName(...)` with `NormalizeProviderNameForConfig(...)`
- [ ] Migrate `BeepStreamConfigFile.Json.cs` line 210: `NormalizeProviderName` body → delegate to `NormalizeProviderNameForConfig`
- [ ] Decide: add `[Obsolete]` on public `BeepStreamConfigFile.NormalizeProviderName` or keep as public forwarding wrapper — check for external callers via grep before deciding
- [ ] Create `Beep.StreamingEvents.Tests/ExampleRegressions/ProviderNormalizationTests.cs` with xUnit `[Theory]` data covering all rows in the alias matrix above
- [ ] `dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj` — zero errors
- [ ] `dotnet test` — all tests green

---

## Intentional behavior changes

| Change | Before | After | Rationale |
|--------|--------|-------|-----------|
| `BeepStreaming.NormalizeProviderName("")` | Returns `"memory"` (own logic) | Returns `"memory"` (via `ForRegistry`) | Same observable behavior — no change |
| `BeepStreamConfigFile.Json.cs NormalizeProviderName("mssql")` | `"sqlserver"` (own logic) | `"sqlserver"` (via `ForConfig`) | Same |
| `BeepStreamConfigFile.Validate()` calling config-layer helper instead of bootstrap | `BeepStreaming.NormalizeProviderName` | `NormalizeProviderNameForConfig` | **Layering fix** — functionally identical for all known inputs |

---

## Verification

```bash
dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj --filter "ProviderNormalization"
```

Expected: zero build warnings related to `NormalizeProviderName`; all theory rows pass.

---

## Rollback

Revert `BeepStreamConfigFile.ProviderNames.cs` (delete), and revert the 4 call sites in `BeepStreamConfigFile.cs`, `BeepStreamConfigFile.Json.cs`, and `BeepStreaming.cs`.

---

## Follow-ups

- Phase 03 key registry may add new provider key aliases; extend `ApplyProviderAliases` in this file (single edit point).
- `BlobObjectStoreFactory.NormalizeProviderName` is tier-specific; revisit only if blob tier gains provider aliases.
