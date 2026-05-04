# Phase 3 — Singleton Enforcement (One-Instance Rule)

> **Goal**: Each stateful primitive (`Timer`, `CancellationTokenSource`, `SemaphoreSlim`,
> `TableExportColumn[]` arrays, `List<BreadcrumbItem>`) exists in exactly **one** place
> in the DI graph or as a static helper — never re-created inside multiple page code-behinds.

---

## Problem statement (from audit)

| Resource type | Where duplicated today | Problem |
|---------------|----------------------|---------|
| `System.Timers.Timer` | `Overview`, `MetricsDashboard` | Two unrelated timer instances with identical logic |
| `CancellationTokenSource` | `Overview` (`_updateCts`), `MetricsDashboard` (`_updateCts`), `MessageBrowser` (`_tailingCts`) | Disposal races; duplicate patterns |
| `SemaphoreSlim(1,1)` | `Overview` (`_historyRefreshLock`) | Should be owned by `MetricsHistoryService` (Phase 1) |
| `TableExportColumn<T>[]` | `TopicList`, `NodeList`, `TenantList`, `ConnectorList` | Static data defined per-page; drifts |
| `List<BreadcrumbItem>` | `MessageBrowser`, `TopicDetail`, `ConnectorDetail` | Repeated `new List<BreadcrumbItem>{ … }` constructions |
| `MudTable<T>?` reference | `TopicList`, `ConsumerGroupList`, 3+ others | One per page is fine — but column definition (above) should not be repeated |

---

## Rules after Phase 3

1. **Timers**: the single `System.Timers.Timer` lives in `PollingPageService` (Phase 1).  No page code-behind may declare a `Timer` field.
2. **CancellationTokenSources**: each domain service owns its own CTS.  A page may hold a *local* short-lived `CancellationToken` only for a single user-initiated action (e.g. "export now") and cancel it on `Dispose`.
3. **Locks / Semaphores**: owned by the service that performs the locked operation.  No semaphore in a page code-behind.
4. **Column arrays**: defined once in a static column-registry class per domain; injected or accessed via a static property.
5. **Breadcrumbs**: built by a `BreadcrumbFactory` static helper; pages call one line to get the list.
6. **Service instances**: `IStreamingAdminClient`, `IStreamingHubService`, and all domain services from Phase 1 must be registered exactly **once** per Blazor circuit (scoped) in `Program.cs`.  No `new XService(...)` in any page.

---

## Concrete actions

### 3.1 — `System.Timers.Timer` → `PollingPageService` only

**Pre-condition**: Phase 1 task 1.4 + 1.5 complete.

Verify that after those tasks:

```bash
# Should return zero results
grep -rn "new System.Timers.Timer" Components/Pages/
```

If any stray `Timer` field remains in a page, move it into the appropriate service.

---

### 3.2 — `CancellationTokenSource` ownership

**Pages that currently create a CTS directly**:

| Page | Field | Ownership after Phase 3 |
|------|-------|------------------------|
| `Overview` | `_updateCts` | Moved to `PollingPageService` (Phase 1 task 1.4) |
| `MetricsDashboard` | `_updateCts` | Moved to `PollingPageService` (Phase 1 task 1.5) |
| `MessageBrowser` | `_tailingCts` | Moved to `MessageTailingService` (Phase 1 task 1.10) |
| Any list page | Local inside `LoadAsync` | OK — scoped to one method call, acceptable |

**Action**: After Phases 1 tasks complete, run audit:

```bash
grep -rn "CancellationTokenSource" Components/Pages/
```

Any result that is a **field** (not a local variable) is a violation.

---

### 3.3 — `SemaphoreSlim` → `MetricsHistoryService`

**Pre-condition**: Phase 1 task 1.8 complete.

`_historyRefreshLock = new SemaphoreSlim(1,1)` must not appear in `Overview.razor.cs` after Phase 1.

Verify:

```bash
grep -rn "SemaphoreSlim" Components/Pages/
```

---

### 3.4 — `TableExportColumn<T>` arrays → Static column registries

**New file location**: `Services/Export/ColumnRegistry.cs`

Create one static class per domain with `readonly` column arrays:

```csharp
public static class TopicColumnRegistry
{
    public static readonly TableExportColumn<TopicDto>[] Columns = new[]
    {
        new TableExportColumn<TopicDto>("Name",           t => t.Name),
        new TableExportColumn<TopicDto>("Partitions",     t => t.Partitions.ToString()),
        new TableExportColumn<TopicDto>("Replication",    t => t.ReplicationFactor.ToString()),
        new TableExportColumn<TopicDto>("Retention (ms)", t => t.RetentionMs.ToString()),
    };
}

public static class NodeColumnRegistry { /* ... */ }
public static class TenantColumnRegistry { /* ... */ }
public static class ConnectorColumnRegistry { /* ... */ }
public static class ConsumerGroupColumnRegistry { /* ... */ }
```

Pages reference them via:

```csharp
Export.ExportAsync("topics", "csv", "text/csv", Items, TopicColumnRegistry.Columns);
```

---

### 3.5 — `List<BreadcrumbItem>` → `BreadcrumbFactory`

**New file location**: `Services/Navigation/BreadcrumbFactory.cs`

```csharp
public static class BreadcrumbFactory
{
    public static List<BreadcrumbItem> TopicDetail(string topicName) =>
        new()
        {
            new BreadcrumbItem("Topics", href: "/topics"),
            new BreadcrumbItem(topicName, href: null, disabled: true)
        };

    public static List<BreadcrumbItem> ConnectorDetail(string connectorName) =>
        new() { /* ... */ };

    public static List<BreadcrumbItem> MessageBrowser(string topic, int partition) =>
        new() { /* ... */ };
}
```

Pages replace inline `new List<BreadcrumbItem> { ... }` with a single call:

```csharp
_breadcrumbs = BreadcrumbFactory.TopicDetail(TopicName);
```

---

### 3.6 — Confirm `IStreamingAdminClient` is scoped-singleton

**Check in `Program.cs`**:

```csharp
// Should appear exactly once, as scoped:
builder.Services.AddScoped<IStreamingAdminClient, StreamingAdminClient>();
// OR via typed HttpClient registration (also scoped by default)
```

No page should create `new StreamingAdminClient(...)`.

**Audit command**:

```bash
grep -rn "new StreamingAdminClient\|new.*AdminClient" Components/Pages/
```

---

### 3.7 — Confirm `IStreamingHubService` is scoped-singleton

```csharp
// Program.cs — should appear exactly once
builder.Services.AddScoped<IStreamingHubService, StreamingHubService>();
```

**Audit command**:

```bash
grep -rn "new StreamingHubService\|new.*HubService" Components/Pages/
```

---

### 3.8 — Full `new SomeService()` audit

Run after all Phase 1 + 2 tasks complete:

```bash
grep -rn "new.*Service(" Components/Pages/
```

Any match that is a field initializer or `OnInitialized` assignment is a violation to fix.

---

### 3.9 — Build verification

Build with zero errors/warnings related to missing registrations.

---

## Definition of done for Phase 3

- No `System.Timers.Timer` or `SemaphoreSlim` field in any page code-behind.
- No `CancellationTokenSource` **field** in any page code-behind.
- `TableExportColumn<T>[]` arrays defined only in `ColumnRegistry.cs` files.
- `BreadcrumbFactory` helper covers all breadcrumb constructions.
- `Program.cs` has exactly one registration per service interface.
- All audit grep searches above return zero results.

---

## Files affected

| File | Action |
|------|--------|
| `Services/Export/ColumnRegistry.cs` | **NEW** — all column arrays |
| `Services/Navigation/BreadcrumbFactory.cs` | **NEW** — breadcrumb builders |
| `Components/Pages/Messaging/TopicList.razor.cs` | Use `TopicColumnRegistry.Columns` |
| `Components/Pages/Infrastructure/NodeList.razor.cs` | Use `NodeColumnRegistry.Columns` |
| `Components/Pages/Tenants/TenantList.razor.cs` | Use `TenantColumnRegistry.Columns` |
| `Components/Pages/Connectors/ConnectorList.razor.cs` | Use `ConnectorColumnRegistry.Columns` |
| `Components/Pages/Messaging/TopicDetail.razor.cs` | Use `BreadcrumbFactory.TopicDetail` |
| `Components/Pages/Connectors/ConnectorDetail.razor.cs` | Use `BreadcrumbFactory.ConnectorDetail` |
| `Components/Pages/Messages/MessageBrowser.razor.cs` | Use `BreadcrumbFactory.MessageBrowser` |
| `Program.cs` | Verify/add one registration per service (no duplicates) |
