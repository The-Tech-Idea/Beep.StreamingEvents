# Phase 04 — Bootstrap Clarity

**Status:** Pending  
**Prerequisites:** Phase 01 complete  
**Risk:** Low-Medium — secondary constructor removed; all call sites must be migrated before merge

---

## Objective

Establish one clear mental model for single-node creation. Mark the legacy `EventStreamingCoordinator` secondary constructor as `[Obsolete]` so new code routes through `BeepStreamRuntimeFactory`. Add XML documentation clarifying when to use `BeepStreaming` vs `BeepStreamRuntimeFactory` directly.

---

## In scope

- XML doc additions on `BeepStreaming`, `BeepStreamingOptions`, and `BeepStreamRuntimeFactory`
- **Remove** the secondary `EventStreamingCoordinator` constructor and migrate all its call sites to the primary `(broker, BeepStreamRuntimeServices)` constructor
- Optional: `BeepStreaming.CreateRuntime(BeepStreamConfigFile)` one-liner

## Out of scope

- Changing runtime creation logic
- Deprecating `BeepStreaming` itself (it remains valid for sample/test code)

---

## Target files

| Path | Change type | Risk |
|------|------------|------|
| `Beep.StreamingEvents/BeepStreaming.cs` | XML doc + optional 1-line method | L |
| `Beep.StreamingEvents/BeepStreamingOptions.cs` | XML doc | L |
| `Beep.StreamingEvents/BeepStreamRuntimeFactory.cs` | XML doc | L |
| `Beep.StreamingEvents/Coordinator/EventStreamingCoordinator.cs` | `[Obsolete]` on secondary ctor | L |

---

## Bootstrap path map

```
BeepStreaming.CreateSingleNode(options)
  ├── if UsesStorageBackedBootstrap(options)
  │     └── BeepStreamRuntimeFactory.Create(options)
  │           returns BeepStreamRuntime   ← full DI bundle
  │           .Node extracted → returned as IBeepStreamNode
  └── else (in-memory)
        └── InMemoryBrokerAdapter + BuildCoordinator()
              └── BeepStreamRuntimeFactory.CreateRuntimeServices(options, broker)
                    returns EventStreamingCoordinator
                    wrapped in BeepStreamingNode → IBeepStreamNode
                    BeepStreamRuntime is NOT returned

BeepStreaming.CreateRuntime(config)  [new convenience method]
  └── BeepStreamRuntimeFactory.Create(config)   ← returns full BeepStreamRuntime
```

---

## XML doc additions

### `BeepStreaming.cs` class-level comment

```xml
/// <summary>
/// Convenience factory for samples, integration tests, and quick-start code.
/// <para>
/// For host applications that need a DI-friendly <see cref="BeepStreamRuntime"/> bundle
/// (including typed access to <c>StorageProvider</c>, <c>Services</c>, <c>BrokerAdapter</c>),
/// prefer <see cref="BeepStreamRuntimeFactory.Create(BeepStreamConfigFile, string?)"/> directly.
/// </para>
/// <para>
/// <b>In-memory nodes</b> created via <see cref="CreateSingleNode"/> do not return
/// a <see cref="BeepStreamRuntime"/> — if you need the runtime bundle for an in-memory node,
/// call <see cref="BeepStreamRuntimeFactory.Create(BeepStreamingOptions)"/> and pass
/// an <see cref="BeepStreamingOptions"/> with no storage provider.
/// </para>
/// </summary>
```

### `BeepStreamingOptions.cs` class-level comment

```xml
/// <summary>
/// Configuration for a single streaming node.
/// <para>
/// When using <see cref="BeepStreaming"/> convenience methods, providers are resolved automatically.
/// When passing this type directly to <see cref="BeepStreamRuntimeFactory"/>, call
/// <see cref="BeepStreaming.ResolveProviders(BeepStreamingOptions, BeepStreamConfigFile)"/> first
/// to populate the concrete service fields from the provider-name strings.
/// </para>
/// </summary>
```

### `BeepStreamRuntimeFactory.cs` class-level comment

```xml
/// <summary>
/// Canonical factory for fully configured <see cref="BeepStreamRuntime"/> bundles.
/// <para>
/// Preferred over <see cref="BeepStreaming"/> for host applications because it:
/// <list type="bullet">
///   <item>Always returns a <see cref="BeepStreamRuntime"/> with all 14 runtime services wired</item>
///   <item>Works identically for in-memory and storage-backed nodes</item>
///   <item>Is DI-friendly (register as singleton, inject where needed)</item>
/// </list>
/// </para>
/// </summary>
```

---

## Remove secondary `EventStreamingCoordinator` constructor

`EventStreamingCoordinator.cs` lines 154–178 (the constructor accepting individual services) is **deleted**.

This constructor delegates to the primary `(broker, BeepStreamRuntimeServices)` constructor via `this(...)`. All callers must be migrated to construct `BeepStreamRuntimeServices` explicitly and pass it:

```csharp
// Before (legacy — removed)
new EventStreamingCoordinator(broker, serializer, schemaRegistry, idempotency, ...)

// After (canonical)
var services = new BeepStreamRuntimeServices(serializer, schemaRegistry, idempotency, ...);
new EventStreamingCoordinator(broker, services, instanceId, adminClient);
```

Migration steps for each call site:
1. Extract all positional arguments after `broker` into a `new BeepStreamRuntimeServices(...)` call
2. Pass the services object as the second argument
3. Pass `instanceId` and `adminClient` as the third/fourth named arguments if needed

---

## Optional: thin `BeepStreaming.CreateRuntime`

```csharp
/// <summary>
/// Returns a fully configured <see cref="BeepStreamRuntime"/> bundle for the given config.
/// Equivalent to calling <see cref="BeepStreamRuntimeFactory.Create(BeepStreamConfigFile, string?)"/> directly.
/// </summary>
public static BeepStreamRuntime CreateRuntime(BeepStreamConfigFile config, string? instanceId = null)
    => BeepStreamRuntimeFactory.Create(config, instanceId);
```

---

## Implementation checklist

- [ ] Add class-level XML doc to `BeepStreaming.cs`
- [ ] Add class-level XML doc to `BeepStreamingOptions.cs`
- [ ] Add class-level XML doc to `BeepStreamRuntimeFactory.cs`
- [ ] Add method-level XML doc to `BeepStreaming.CreateSingleNode` noting in-memory vs storage-backed path
- [ ] Grep `new EventStreamingCoordinator(broker, serializer,` across entire solution — list every call site
- [ ] Migrate each call site to `new BeepStreamRuntimeServices(...)` + primary constructor
- [ ] **Delete** the secondary constructor from `EventStreamingCoordinator.cs` lines 154–178
- [ ] (Optional) Add `BeepStreaming.CreateRuntime(BeepStreamConfigFile, string?)` one-liner
- [ ] `dotnet build` solution — zero errors
- [ ] `dotnet test` — all green

---

## Secondary constructor usage inventory

> Fill in during implementation by running:
> ```bash
> grep -rn "new EventStreamingCoordinator(" --include="*.cs"
> ```

| File | Line | Migration action |
|------|------|-----------------|
| *(to be filled during implementation)* | | |

---

## Intentional behavior changes

| Change | Before | After | Rationale |
|--------|--------|-------|-----------|
| Secondary constructor removed | Callers could pass individual services without `BeepStreamRuntimeServices` | Callers must use `BeepStreamRuntimeServices` | Removes the silent omission of 9 services; all coordinators are fully configured |

---

## Verification

```bash
dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj
dotnet build   # full solution — zero errors
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj
```

---

## Rollback

Restore the secondary constructor body in `EventStreamingCoordinator.cs`. Revert migrated call sites.

---

## Follow-ups

- Any integration tests that created coordinators via the removed constructor must use `BeepStreamRuntimeFactory` or construct `BeepStreamRuntimeServices` directly.
- Phase 06 (coordinator/engine boundary) builds on the now-clean single-constructor coordinator.
