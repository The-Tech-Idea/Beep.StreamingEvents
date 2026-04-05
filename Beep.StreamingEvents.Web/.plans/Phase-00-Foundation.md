# Phase 00 — Foundation & Project Wiring

> **Goal**: Wire all Aspire projects together, install NuGet packages, establish base admin shell layout, global CSS, and verify a clean build.  
> **Output**: A running Aspire dashboard with the admin shell layout visible at `https://localhost:5001`.  
> **Depends on**: Nothing — this is the starting point.

---

## R3 Alignment Notes

- **Web.Contracts project already exists** — contains `IStreamingAdminClient` (~80 methods), `INotificationService`, `IStreamingHubClient`, `HubGroupNames`, `ApiRouteConstants` (24 routes), 7 SignalR ViewModels
- **Core DTOs already exist** in `TheTechIdea.Beep.StreamandEvents.Admin.Dtos` — do NOT recreate
- **`OperationResult<T>`** and **`PagedResult<T>`** already in core — reference, don't redefine
- **`IStreamingAdminService`** already in core with ~130 methods — ApiService wraps it
- **PrometheusExporter** already in separate `Beep.StreamingEvents.Prometheus` project

---

## Prerequisites

- .NET 10 SDK installed
- `Beep.StreamingEvents` core project builds cleanly (R3 implementation complete)
- Aspire workload installed (`dotnet workload install aspire`)

---

## TODO Checklist

### 00-A — NuGet Packages & Project References

#### `Beep.StreamingEvents.Web.Web.csproj`
- [ ] `<PackageReference Include="MudBlazor" Version="7.*" />`
- [ ] `<PackageReference Include="Fluxor.Blazor.Web" Version="5.*" />`
- [ ] `<PackageReference Include="Fluxor.Blazor.Web.ReduxDevTools" Version="5.*" />`
- [x] MudBlazor built-in charts used (`MudChart`) — no extra chart package required
- [ ] `<PackageReference Include="Microsoft.AspNetCore.SignalR.Client" Version="10.*" />`
- [ ] `<ProjectReference>` → `Beep.StreamingEvents.Web.Contracts` (for `IStreamingAdminClient`, `INotificationService`, `ApiRouteConstants`, ViewModels)

#### `Beep.StreamingEvents.Web.ApiService.csproj`
- [ ] `<PackageReference Include="Microsoft.AspNetCore.OpenApi" Version="10.*" />` *(verify present)*
- [ ] `<ProjectReference>` → `Beep.StreamingEvents.csproj` (core — for `IStreamingAdminService`, all DTOs, `OperationResult<T>`)
- [ ] `<ProjectReference>` → `Beep.StreamingEvents.Web.Contracts` (shared route constants, hub interfaces)
- [ ] `<ProjectReference>` → `Beep.StreamingEvents.Prometheus` (optional — if exposing scrape endpoint)

> **Why no MediatR?** `EventStreamingCoordinator` already exposes all admin operations via
> `IStreamingAdminService` (~130 methods). The pattern is: `endpoint → IStreamingAdminService → coordinator.Method()`.

### 00-B — AppHost Wiring

**Target file**: `Beep.StreamingEvents.Web.AppHost/AppHost.cs`

- [ ] Rename default `apiservice` → keep; rename `webfrontend` → keep
- [ ] Add `WithReference(apiService)` and `WaitFor(apiService)` to webfrontend (already present — verify)
- [ ] Add Aspire Dashboard telemetry endpoint (handled by `ServiceDefaults`)
- [ ] Add OpenTelemetry Prometheus scrape target (optional in dev)

```csharp
// AppHost.cs — complete skeleton
var builder = DistributedApplication.CreateBuilder(args);

var apiService = builder.AddProject<Projects.Beep_StreamingEvents_Web_ApiService>("apiservice")
    .WithHttpHealthCheck("/health");

builder.AddProject<Projects.Beep_StreamingEvents_Web_Web>("webfrontend")
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(apiService)
    .WaitFor(apiService);

builder.Build().Run();
```

### 00-C — ServiceDefaults

**Target file**: `Beep.StreamingEvents.Web.ServiceDefaults/Extensions.cs`

- [ ] Verify OpenTelemetry traces, metrics, logs are configured
- [ ] Verify health check endpoints (`/health`, `/alive`) are mapped
- [ ] Add `StreamingEventSource` activity source to telemetry sources list

### 00-D — Constants Files

> **`ApiRouteConstants`** already exists in `Web.Contracts/Constants/ApiRouteConstants.cs` with 24 route prefixes.
> Both Web.Web and ApiService reference it from Contracts. Do NOT duplicate.

**Existing routes (from Web.Contracts — verify, don't recreate):**
```
api/v1/cluster, nodes, topics, consumers, messages, dlq, sagas, schemas, tenants, metrics,
storage, health, acls, connectors, replication, functions, kv, objects, query, alerts,
rate-limits, subscriptions, encryption-keys, lineage
```

**Target folder**: `Beep.StreamingEvents.Web.Web/Constants/` (web-only constants)

#### `NavConstants.cs`
```csharp
namespace Beep.StreamingEvents.Web.Web.Constants;

public static class NavConstants
{
    // Core
    public const string Dashboard    = "/";
    public const string Topics       = "/topics";
    public const string Consumers    = "/consumers";
    public const string Messages     = "/messages";
    public const string Dlq          = "/dlq";
    public const string Sagas        = "/sagas";
    public const string Schemas      = "/schemas";
    public const string Tenants      = "/tenants";
    public const string Metrics      = "/metrics";
    public const string Storage      = "/storage";
    public const string Security     = "/security";
    // New domains (R3)
    public const string Connectors   = "/connectors";
    public const string Replication  = "/replication";
    public const string Functions    = "/functions";
    public const string KvStore      = "/kv-store";
    public const string Query        = "/query";       // BeepQL console
    public const string Lineage      = "/lineage";
    public const string Encryption   = "/encryption";
    public const string RateLimits   = "/rate-limits";
    public const string Subscriptions = "/subscriptions";
}
```

#### `UiConstants.cs`
```csharp
namespace Beep.StreamingEvents.Web.Web.Constants;

public static class UiConstants
{
    public const string AppName      = "Beep Streaming Admin";
    public const string AppVersion   = "1.0.0";
    public const int    PageSize     = 25;
    public const int    ChartRefreshMs = 2000;
}
```

> **Note**: No `ApiRouteConstants.cs` needed in either Web.Web or ApiService — both reference `Beep.StreamingEvents.Web.Contracts.Constants.ApiRouteConstants`.
```

### 00-E — Admin Shell Layout

**Target files**:
- `Web.Web/Components/Layout/AdminLayout.razor`
- `Web.Web/Components/Layout/AdminLayout.razor.cs`
- `Web.Web/Components/Layout/NavMenu.razor`
- `Web.Web/Components/Layout/NavMenu.razor.cs`

#### `AdminLayout.razor` skeleton
```razor
@inherits LayoutComponentBase
@using MudBlazor

<MudThemeProvider Theme="_theme" />
<MudPopoverProvider />
<MudDialogProvider />
<MudSnackbarProvider />

<MudLayout>
    <MudAppBar Elevation="1" Color="Color.Surface">
        <MudIconButton Icon="@Icons.Material.Filled.Menu" Edge="Edge.Start"
                       OnClick="@ToggleDrawer" />
        <MudText Typo="Typo.h6" Class="ml-3">Beep Streaming Admin</MudText>
        <MudSpacer />
        <ClusterStatusBadge />
    </MudAppBar>

    <MudDrawer @bind-Open="_drawerOpen" Elevation="2" Variant="DrawerVariant.Responsive">
        <NavMenu />
    </MudDrawer>

    <MudMainContent>
        <MudContainer MaxWidth="MaxWidth.ExtraLarge" Class="pt-4">
            @Body
        </MudContainer>
    </MudMainContent>
</MudLayout>
```

#### `NavMenu.razor` structure (groups mirror Kafka UI nav)
```
🏠  Overview
📋  Topics
👥  Consumer Groups
📨  Messages
🛡️  Reliability
    ├── Dead Letter Queue
    └── Sagas
📐  Schemas
🏢  Tenants
📊  Metrics
🗄️  Storage
```

### 00-F — MudBlazor + Fluxor Registration (`Program.cs`)

**Target file**: `Beep.StreamingEvents.Web.Web/Program.cs`

- [ ] `builder.Services.AddMudServices()`
- [ ] `builder.Services.AddFluxor(o => o.ScanAssemblies(typeof(Program).Assembly).UseReduxDevTools())`
- [ ] `builder.Services.AddHttpClient<IStreamingAdminClient, StreamingAdminHttpClient>(...)`
- [ ] Remove default `WeatherApiClient` registration and file

### 00-G — ApiService Registration (`Program.cs`)

**Target file**: `Beep.StreamingEvents.Web.ApiService/Program.cs`

- [ ] `builder.Services.AddSingleton<EventStreamingCoordinator>(sp => ...)`  *(configure broker adapter)*
- [ ] `builder.Services.AddSingleton<IStreamingAdminService, StreamingAdminService>()`
- [ ] Register SignalR: `builder.Services.AddSignalR()`
- [ ] Map endpoint groups: `app.MapClusterEndpoints()`, `app.MapTopicEndpoints()`, etc.
- [ ] Map hub: `app.MapHub<StreamingHub>("/hubs/streaming")`
- [ ] Remove weather forecast sample code

### 00-H — `_Imports.razor` Updates

**Target file**: `Beep.StreamingEvents.Web.Web/Components/_Imports.razor`

- [ ] Add `@using MudBlazor`
- [ ] Add `@using Fluxor`
- [ ] Add `@using Fluxor.Blazor.Web.Components`
- [ ] Add `@using Beep.StreamingEvents.Web.Web.Constants`
- [ ] Add `@using Beep.StreamingEvents.Web.Web.Services`
- [ ] Add `@using Beep.StreamingEvents.Web.Web.Store`

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `Web.Web.csproj` | Web.Web | Edit — add NuGets |
| `ApiService.csproj` | ApiService | Edit — add NuGets + project ref |
| `AppHost.cs` | AppHost | Edit — verify wiring |
| `Constants/ApiRouteConstants.cs` | Web.Web | Create |
| `Constants/NavConstants.cs` | Web.Web | Create |
| `Constants/UiConstants.cs` | Web.Web | Create |
| `Constants/ApiRouteConstants.cs` | ApiService | Create |
| `Components/Layout/AdminLayout.razor` | Web.Web | Create |
| `Components/Layout/AdminLayout.razor.cs` | Web.Web | Create |
| `Components/Layout/NavMenu.razor` | Web.Web | Create |
| `Components/Layout/NavMenu.razor.cs` | Web.Web | Create |
| `Components/_Imports.razor` | Web.Web | Edit |
| `Program.cs` | Web.Web | Edit |
| `Program.cs` | ApiService | Edit |

---

## Verification Criteria

1. `dotnet build` on `Beep.StreamingEvents.Web.AppHost` → **0 errors**
2. `dotnet run --project AppHost` → Aspire dashboard opens, both services shown green
3. Navigating to `https://localhost:5001` shows admin shell with nav menu
4. `/health` returns 200 on both services
5. No WeatherForecast references remain
6. MudBlazor `MudThemeProvider` is in layout (no raw Blazor bootstrap)
