# Phase 00 — Baseline Duplication Inventory

**Status:** Complete (documentation only — no code changes)  
**Baseline date:** 2026-04-08

---

## Objective

Enumerate every duplication, redundancy, or architectural inconsistency identified by reading all relevant source files in full. Each finding is tagged with its canonical owner and target phase.

**In scope:** All findings discoverable by static analysis of the files listed in [README.md](README.md).  
**Out of scope:** Runtime behavior changes, test rewrites, new features.

---

## Duplication matrix

| # | Pattern | Locations | Behavior variance | Canonical owner | Target phase | Risk |
|---|---------|-----------|-------------------|-----------------|--------------|------|
| 1 | `NormalizeProviderName` — 3 implementations | `BeepStreaming.cs:346`, `BeepStreamConfigFile.Json.cs:210`, `BlobObjectStoreFactory` | Yes — null-return semantics differ, alias sets differ | `BeepStreamConfigFile.ProviderNames.cs` (new partial) | Phase 01 | M |
| 2 | Layering violation: `Validate()` calls `BeepStreaming` | `BeepStreamConfigFile.cs:152,227` | n/a — wrong layer | `BeepStreamConfigFile` (use own normalization) | Phase 01 | M |
| 3 | File path validation block — 6 duplications | `BeepStreamConfigFile.cs:38,47`, `Json.cs:227,237`, `Legacy.cs:21,32` | Yes — `Path.GetFullPath` only in Legacy; absolute paths inconsistent | `BeepStreamConfigFile.IO.cs` (new partial) | Phase 02 | L |
| 4 | Double JSON parse in diagnostics path | `BeepStreamConfigFile.Legacy.cs:15–18` (`ParseJsonWithDiagnostics` → `AnalyzeJsonWarnings` + `ParseJson`) | No — same text parsed twice; minor perf waste | `BeepStreamConfigFile.IO.cs` (shared doc parse) | Phase 02 | L |
| 5 | Three overlapping key sets with no shared source | `BeepStreamConfigFile.Json.cs:25 (JsonFriendlyKeys)`, `Json.cs:48 (NodeRecordStructuredKeys)`, `BeepStreamHostConfiguration.cs:15 (KnownBindings)` | No — drift causes silent omissions on new keys | `BeepStreamConfigFile.Keys.cs` (new partial) | Phase 03 | M |
| 6 | Two single-node bootstrap paths; in-memory never returns `BeepStreamRuntime` | `BeepStreaming.cs:265`, `BeepStreamRuntimeFactory.cs:130` | Yes — storage-backed path returns full bundle; in-memory returns `IBeepStreamNode` only | `BeepStreamRuntimeFactory` (canonical); `BeepStreaming` (convenience) | Phase 04 | L |
| 7 | Legacy `EventStreamingCoordinator` constructor silently omits 9 services | `EventStreamingCoordinator.cs:154–178` | Yes — 9 services unavailable in coordinators created with legacy ctor | Mark `[Obsolete]`; keep primary `(broker, BeepStreamRuntimeServices)` ctor | Phase 04 | M |
| 8 | `IConsumerOffsetStore` vs `ICheckpointStore` — undocumented boundary | `IConsumerOffsetStore.cs`, `Providers/InMemory/Stores/InMemoryCheckpointStore.cs` | No — separate abstraction levels, incompatible schemas | XML docs + `Docs/ConsumerPositionContracts.md` | Phase 05 | L |
| 9 | `InProcessStreamTransaction` — nested private class with zero coordinator dependencies | `EventStreamingCoordinator.Transaction.cs:169–198` | No — extraction is mechanical | `Coordinator/InProcessStreamTransaction.cs` (new file) | Phase 06 | L |
| 10 | `OidcTokenValidator` raw `HttpClient` instantiation | `Security/OidcTokenValidator.cs:31` | No — socket exhaustion risk in hosted scenarios | Accept injected `HttpClient`; keep inline `new()` as fallback | Phase 07 | L |

---

## Finding 1 detail — Three divergent `NormalizeProviderName` implementations

| Location | Method signature | Null/empty → | Strips `-`/`_`/spaces | `inmemory`→`memory` | `mssql`→`sqlserver` |
|----------|-----------------|--------------|----------------------|----------------------|----------------------|
| `BeepStreaming.cs` line 346 | `internal static string NormalizeProviderName(string name)` | `"memory"` | No | Yes | No |
| `BeepStreamConfigFile.Json.cs` line 210 | `public static string? NormalizeProviderName(string? providerName)` | `null` | Yes | Yes | Yes |
| `BlobObjectStoreFactory` | `NormalizeProviderName(raw, fallback)` | `fallback` | No | n/a | n/a |

**Layering violation:** `BeepStreamConfigFile.Validate()` (config model layer) calls `BeepStreaming.NormalizeProviderName` (bootstrap layer) at lines 152 and 227.

---

## Finding 2 detail — File path validation inconsistency

All 6 read methods repeat:
```csharp
if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException(...);
if (!File.Exists(filePath))              throw new FileNotFoundException(...);
```
Only `LoadJsonWithDiagnostics` and `LoadJsonWithDiagnosticsAsync` additionally call `Path.GetFullPath(filePath)` before reading. This means `FileNotFoundException.FileName` contains a relative path from `LoadJson` but an absolute path from `LoadJsonWithDiagnostics` for the same input.

---

## Finding 3 detail — Key set drift example

| Key | `JsonFriendlyKeys` | `NodeRecordStructuredKeys` | `KnownBindings` |
|-----|--------------------|---------------------------|-----------------|
| `node.id` | ✓ | ✓ | ✓ |
| `node.display.name` | ✓ | ✗ | ✗ |
| `node.metrics.port` | ✓ | ✓ | ✗ |
| `http.health.enabled` | ✓ | ✗ | ✗ |
| `checkpoint.provider` | ✗ | ✗ | ✓ |
| `tier.enabled` | ✗ | ✗ | ✓ |

Adding a new provider key (e.g. `vector.store.provider`) requires 3 independent edits with no enforcement.

---

## Finding 4 detail — Legacy `EventStreamingCoordinator` constructor gap

Primary constructor (`EventStreamingCoordinator.cs` line 135) accepts `BeepStreamRuntimeServices` — captures all 14 runtime services.

Secondary constructor (`EventStreamingCoordinator.cs` line 154) accepts individual services. **Silently omits:**
- `ICheckpointStore`
- `IEventStore`
- `ISagaStateStore<object>`
- `IOffsetSeeker`
- `ISchemaRegistry` (store)
- `IDistributedLock`
- `IDlqReprocessor`
- `IConsumerLagMonitor`
- `ITenantStreamRegistry`
- `ISnapshotStore<object>`

Any coordinator created via this constructor will `null`-reference features that depend on these stores.

---

## Finding 5 detail — `IConsumerOffsetStore` vs `ICheckpointStore`

| Aspect | `IConsumerOffsetStore` | `ICheckpointStore` |
|--------|------------------------|---------------------|
| Partition key | `int partition` | `string partitionKey` |
| Other fields | `groupId`, `topic`, `offset` | `topic`, `consumerGroup`, `CommittedAt` |
| Used by | `ConsumerGroupCoordinator` (cluster), `StorageBackedBrokerAdapter` | `BeepStreamRuntimeServices`, `StreamConsumerRuntime` |
| Scope | Broker group protocol | Application pipeline position |

These must **never** be merged. They model the same concept at different layers with incompatible schemas.

---

## Finding 6 detail — `InProcessStreamTransaction`

Located in `EventStreamingCoordinator.Transaction.cs` lines 169–198.  
- Implements `IStreamTransaction` fully.
- Has **zero** `EventStreamingCoordinator` field references.
- Only accessed via `private static IStreamTransaction CreateTransaction() => new InProcessStreamTransaction()`.
- Violates the one-class-per-file principle.

---

## Finding 7 detail — `OidcTokenValidator` raw `HttpClient`

`Security/OidcTokenValidator.cs` line 31:
```csharp
private readonly HttpClient _http = new();
```
In `CheckRevocationAsync` this client makes HTTP requests to the OIDC introspection endpoint. In long-lived hosts (ASP.NET Core, etc.), a raw `new HttpClient()` is never disposed and does not rotate DNS. Correct pattern: accept `HttpClient` via constructor, use `new()` as the no-arg fallback only.

---

## Canonical owner summary

| Canonical owner | Phases that write to it |
|-----------------|------------------------|
| `BeepStreamConfigFile.ProviderNames.cs` (new partial) | 01 |
| `BeepStreamConfigFile.IO.cs` (new partial) | 02 |
| `BeepStreamConfigFile.Keys.cs` (new partial) | 03 |
| `BeepStreaming.cs` (XML docs + thin API) | 04 |
| `EventStreamingCoordinator.cs` (`[Obsolete]` on ctor) | 04 |
| `IConsumerOffsetStore.cs` + `ICheckpointStore` (XML) | 05 |
| `Coordinator/InProcessStreamTransaction.cs` (new file) | 06 |
| `Security/OidcTokenValidator.cs` (HttpClient injection) | 07 |
