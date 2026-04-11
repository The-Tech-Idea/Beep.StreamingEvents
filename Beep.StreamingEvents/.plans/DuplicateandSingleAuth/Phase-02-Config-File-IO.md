# Phase 02 — Config File IO Deduplication

**Status:** Pending  
**Prerequisites:** Phase 01 complete  
**Risk:** Low — path validation helpers; one intentional behavior change documented below

---

## Objective

Extract the repeated 3-line null/exist/throw file path guard into a single private helper partial `BeepStreamConfigFile.IO.cs`. Ensure `Path.GetFullPath` is called consistently in all 6 read methods. Optionally eliminate the double `JsonDocument.Parse` in the diagnostics path.

---

## In scope

- New partial `BeepStreamConfigFile.IO.cs` with `ResolveReadPath`, `ReadConfigText`, `ReadConfigTextAsync`
- Migration of all 6 load methods to use the shared helpers
- Consistent `Path.GetFullPath` in every read path
- Optional: single-parse refactor for `ParseJsonWithDiagnostics`

## Out of scope

- Write-path helpers (`SaveJson`, `SaveJsonAsync`) — these already call `GetFullPath`; no change needed
- Changes to config parsing logic itself

---

## Target files

| Path | Change type | Risk |
|------|------------|------|
| `Beep.StreamingEvents/BeepStreamConfigFile.IO.cs` | New file | L |
| `Beep.StreamingEvents/BeepStreamConfigFile.cs` | Refactor — lines 38, 47 | L |
| `Beep.StreamingEvents/BeepStreamConfigFile.Json.cs` | Refactor — lines 227, 237 | L |
| `Beep.StreamingEvents/BeepStreamConfigFile.Legacy.cs` | Refactor — lines 21, 32 | L |
| `Beep.StreamingEvents.Tests/…/ConfigFileIOTests.cs` | New test file | L |

---

## New file: `BeepStreamConfigFile.IO.cs`

```csharp
namespace TheTechIdea.Beep.StreamandEvents;

public sealed partial class BeepStreamConfigFile
{
    /// <summary>
    /// Validates <paramref name="filePath"/>, resolves to an absolute path,
    /// and throws descriptive exceptions if null, whitespace, or not found.
    /// </summary>
    private static string ResolveReadPath(string filePath, string paramName = "filePath")
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Config file path must not be null or whitespace.", paramName);
        var fullPath = Path.GetFullPath(filePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Config file not found: '{fullPath}'", fullPath);
        return fullPath;
    }

    /// <summary>
    /// Resolves the path and reads the file text synchronously.
    /// </summary>
    private static (string FullPath, string Text) ReadConfigText(
        string filePath, string paramName = "filePath")
    {
        var fullPath = ResolveReadPath(filePath, paramName);
        return (fullPath, File.ReadAllText(fullPath));
    }

    /// <summary>
    /// Resolves the path and reads the file text asynchronously.
    /// </summary>
    private static async Task<(string FullPath, string Text)> ReadConfigTextAsync(
        string filePath, string paramName = "filePath", CancellationToken ct = default)
    {
        var fullPath = ResolveReadPath(filePath, paramName);
        return (fullPath, await File.ReadAllTextAsync(fullPath, ct).ConfigureAwait(false));
    }
}
```

---

## Call site migrations (all 6 read methods)

| Method | File | Before | After |
|--------|------|--------|-------|
| `Load(string filePath)` | `BeepStreamConfigFile.cs:38` | 3-line inline guard + `File.ReadAllText` | `var (_, text) = ReadConfigText(filePath); return Parse(text);` |
| `LoadAsync(string filePath, CancellationToken)` | `BeepStreamConfigFile.cs:47` | 3-line inline guard + `File.ReadAllTextAsync` | `var (_, text) = await ReadConfigTextAsync(filePath, ct: ct); return Parse(text);` |
| `LoadJson(string filePath)` | `BeepStreamConfigFile.Json.cs:227` | 3-line inline guard, no GetFullPath | `var (_, text) = ReadConfigText(filePath); return ParseJson(text);` |
| `LoadJsonAsync(string filePath, CancellationToken)` | `BeepStreamConfigFile.Json.cs:237` | 3-line inline guard, no GetFullPath | `var (_, text) = await ReadConfigTextAsync(filePath, ct: ct); return ParseJson(text);` |
| `LoadJsonWithDiagnostics(string filePath)` | `BeepStreamConfigFile.Legacy.cs:21` | inline guard + manual GetFullPath | `var (fullPath, text) = ReadConfigText(filePath); return ParseJsonWithDiagnostics(text, fullPath);` |
| `LoadJsonWithDiagnosticsAsync(string, CancellationToken)` | `BeepStreamConfigFile.Legacy.cs:32` | inline guard + manual GetFullPath | `var (fullPath, text) = await ReadConfigTextAsync(filePath, ct: ct); return ParseJsonWithDiagnostics(text, fullPath);` |

---

## Optional: Eliminate double JSON parse in diagnostics

Current flow:
```
ParseJsonWithDiagnostics(text, sourcePath)
  ├── AnalyzeJsonWarnings(text, sourcePath)  → JsonDocument.Parse(text)  [parse #1]
  └── ParseJson(text)                        → JsonDocument.Parse(text)  [parse #2]
```

Proposed refactor:
```csharp
public static BeepStreamConfigLoadReport ParseJsonWithDiagnostics(
    string text, string? sourcePath = null)
{
    if (string.IsNullOrWhiteSpace(text))
        return new BeepStreamConfigLoadReport(new BeepStreamConfigFile(), []);

    using var doc = JsonDocument.Parse(text, JsonOptions);   // single parse
    var warnings = AnalyzeJsonWarningsFromDoc(doc, sourcePath);
    var config   = ParseJsonFromDoc(doc);
    return new BeepStreamConfigLoadReport(config, warnings);
}
```

- `AnalyzeJsonWarnings(string text, string? sourcePath)` gains an overload `AnalyzeJsonWarningsFromDoc(JsonDocument, string?)` 
- `ParseJson(string text)` gains an overload `ParseJsonFromDoc(JsonDocument)`
- Public signatures (string overloads) remain for external callers

This is an optional optimization step — include if scope allows, otherwise defer to a follow-up.

---

## Implementation checklist

- [ ] Create `Beep.StreamingEvents/BeepStreamConfigFile.IO.cs` with the three helpers above
- [ ] Migrate `BeepStreamConfigFile.cs` `Load` (line 38) to use `ReadConfigText`
- [ ] Migrate `BeepStreamConfigFile.cs` `LoadAsync` (line 47) to use `ReadConfigTextAsync`
- [ ] Migrate `BeepStreamConfigFile.Json.cs` `LoadJson` (line 227) to use `ReadConfigText`
- [ ] Migrate `BeepStreamConfigFile.Json.cs` `LoadJsonAsync` (line 237) to use `ReadConfigTextAsync`
- [ ] Migrate `BeepStreamConfigFile.Legacy.cs` `LoadJsonWithDiagnostics` (line 21) to use `ReadConfigText`
- [ ] Migrate `BeepStreamConfigFile.Legacy.cs` `LoadJsonWithDiagnosticsAsync` (line 32) to use `ReadConfigTextAsync`
- [ ] (Optional) Refactor `ParseJsonWithDiagnostics` for single JSON parse
- [ ] Write `ConfigFileIOTests.cs`:
  - `LoadJson_RelativePath_ThrowsFileNotFoundWithAbsolutePath`
  - `LoadJsonWithDiagnostics_RelativePath_ThrowsFileNotFoundWithAbsolutePath`
  - `LoadJson_AndLoadJsonWithDiagnostics_ProduceSameExceptionForMissingFile`
  - `Load_NullPath_ThrowsArgumentException`
  - `LoadJson_NullPath_ThrowsArgumentException`
- [ ] `dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj` — zero errors
- [ ] `dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj` — all green

---

## Intentional behavior changes

| Change | Before | After | Rationale |
|--------|--------|-------|-----------|
| `LoadJson` / `LoadJsonAsync` — `FileNotFoundException.FileName` | Relative path (e.g. `"config.json"`) | Absolute path (e.g. `"C:\app\config.json"`) | Strictness improvement; absolute paths in exceptions are always more useful for diagnostics |
| `Load` / `LoadAsync` — `FileNotFoundException.FileName` | May be relative or absolute depending on caller | Always absolute | Same strictness improvement |

---

## Verification

```bash
dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj --filter "ConfigFileIO"
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj --filter "FullyQualifiedName~ConfigurationCentralizationRegressionTest"
```

---

## Rollback

Delete `BeepStreamConfigFile.IO.cs` and revert the 6 load methods to their prior inline guard forms.

---

## Follow-ups

- Snapshot tests that assert on `FileNotFoundException.Message` substring — update to use `Contains(Path.GetFullPath(...))`  rather than a literal relative path.
- Phase 03 (key registry) does not depend on this; can proceed in parallel after Phase 01.
