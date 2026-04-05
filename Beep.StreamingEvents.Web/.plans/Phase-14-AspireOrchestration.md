# Phase 14 — Aspire Orchestration

> **Goal**: Complete `.NET Aspire` AppHost wiring — service discovery, environment injection, health dashboard,
> container resources (Redis, Postgres if needed), named HTTP clients, service defaults, and local dev launch profile.  
> **Reference**: .NET Aspire 9 AppHost patterns / Microsoft Learn Aspire docs.  
> **Depends on**: Phase 00 (initial wiring), all service implementations.

---

## R3 Alignment Notes

> **Extracted R3 projects** — The Aspire AppHost should reference:
> - `Beep.StreamingEvents.Prometheus` — separate project for Prometheus metrics export
> - `Beep.StreamingEvents.Query` / `Beep.StreamingEvents.Script` — BeepQL engine
> - `Beep.StreamingEvents.Web.Contracts` — shared DTOs/interfaces between Web.Web and ApiService
>
> **ApiRouteConstants** — Already in `Web.Contracts` (24 route prefixes). Do **not** create
> a duplicate `ApiRoutes.cs` in ApiService; import from Contracts.
>
> **Endpoint registration** — Expanded from 10 to 20+ endpoint groups (Phase 02).
>
> **HTTP clients** — Expanded from 10 to 19+ typed clients (Phase 03).

---

## Project Layout Recap

```
Beep.StreamingEvents.Web/
├── Beep.StreamingEvents.Web.AppHost/        ← .NET Aspire orchestrator
│   ├── Program.cs                           ← Main Aspire entry point
│   └── appsettings.json
├── Beep.StreamingEvents.Web.ApiService/     ← Minimal API backend
│   ├── Program.cs
│   └── ...
├── Beep.StreamingEvents.Web.Web/            ← Blazor Server frontend
│   ├── Program.cs
│   └── ...
└── Beep.StreamingEvents.Web.ServiceDefaults/ ← Shared OpenTelemetry + health
    └── Extensions.cs
```

---

## TODO Checklist

### 14-A — AppHost Program.cs (Full Wiring)

**File**: `Beep.StreamingEvents.Web.AppHost/Program.cs`

- [ ] `var builder = DistributedApplication.CreateBuilder(args)`
- [ ] Add streaming node config file as a named parameter:
  ```csharp
  var streamingConfig = builder.AddParameter("streaming-config-path", secret: false);
  ```
- [ ] Add ApiService project:
  ```csharp
  var apiService = builder.AddProject<Projects.ApiService>("apiservice")
      .WithEnvironment("Streaming__ConfigPath", streamingConfig);
  ```
- [ ] Add Web.Web Blazor project:
  ```csharp
  var webApp = builder.AddProject<Projects.Web>("webapp")
      .WithReference(apiService)
      .WaitFor(apiService);
  ```
- [ ] Add optional Redis for distributed cache (phase toggle via config):
  ```csharp
  var cache = builder.AddRedis("cache").WithRedisInsight();
  // apiService.WithReference(cache);
  ```
- [ ] Add optional Postgres for audit log persistence:
  ```csharp
  var postgres = builder.AddPostgres("postgres")
      .WithPgAdmin()
      .AddDatabase("beepaudit");
  // apiService.WithReference(beepaudit);
  ```
- [ ] `builder.Build().Run()`

---

### 14-B — AppHost Configuration Files

**File**: `Beep.StreamingEvents.Web.AppHost/appsettings.json`
- [ ] `"Aspire": { "Dashboard": { "OtlpEndpointUrl": "..." } }` placeholder
- [ ] Logging section for Aspire dashboard verbosity

**File**: `Beep.StreamingEvents.Web.AppHost/appsettings.Development.json`
- [ ] `streaming-config-path` parameter default: `./node.properties`
- [ ] All services use `http` in local dev (no TLS)

---

### 14-C — ServiceDefaults Extensions (Shared)

**File**: `Beep.StreamingEvents.Web.ServiceDefaults/Extensions.cs`

- [ ] `AddServiceDefaults(this IHostApplicationBuilder builder)`:
  - Add OpenTelemetry (traces + metrics + logs) → Aspire OTLP exporter
  - Add `ServiceDiscovery` (`builder.Services.AddServiceDiscovery()`)
  - Add health checks: `AddHealthChecks()` + `/health` and `/alive` endpoints
  - Add default resilience pipeline (`AddStandardResilienceHandler`)
  - Configure `IHttpClientFactory` with service discovery resolver

- [ ] `MapDefaultEndpoints(this WebApplication app)`:
  - Map `/health` (liveness) and `/alive` (readiness) using `Microsoft.AspNetCore.Diagnostics.HealthChecks`

---

### 14-D — ApiService Program.cs (Full Wiring)

**File**: `Beep.StreamingEvents.Web.ApiService/Program.cs`

- [ ] `builder.AddServiceDefaults()`
- [ ] Register streaming coordinator:
  ```csharp
  builder.Services.AddSingleton<EventStreamingCoordinator>(sp => {
      var configPath = builder.Configuration["Streaming:ConfigPath"] ?? "node.properties";
      return BeepStreaming.CreateFromConfig(configPath);
  });
  ```
- [ ] Register `IStreamingAdminService`: already available from core; register via
  ```csharp
  builder.Services.AddSingleton<IStreamingAdminService>(sp =>
      sp.GetRequiredService<EventStreamingCoordinator>());
  ```
- [ ] Register `IApiKeyStore`, `IAuditLogStore` (in-memory or DB-backed)
- [ ] Add authentication via `builder.Services.AddBeepAuthentication(builder.Configuration)`
- [ ] Add authorization policies via `builder.Services.AddBeepAuthorizationPolicies()`
- [ ] Add CORS policy (allow Web.Web origin from Aspire service discovery)
- [ ] Add OpenAPI / Swagger: `builder.Services.AddOpenApi()`
- [ ] Map all endpoint groups: `app.MapClusterEndpoints()`, `app.MapTopicEndpoints()`, etc.
- [ ] `app.MapDefaultEndpoints()`
- [ ] `app.MapOpenApi()` (dev only)
- [ ] `app.Run()`

---

### 14-E — ApiService Endpoint Registration Pattern

**Folder**: `Endpoints/` — `EndpointExtensions.cs`

#### `EndpointExtensions.cs`
- [ ] Single static extension class: `MapAllBeepEndpoints(this WebApplication app)`
- [ ] Calls each endpoint module (20+ R3 groups):
  ```csharp
  app.MapClusterEndpoints();
  app.MapTopicEndpoints();
  app.MapConsumerGroupEndpoints();
  app.MapProducerEndpoints();
  app.MapReliabilityEndpoints();
  app.MapSchemaEndpoints();
  app.MapTenantEndpoints();
  app.MapMetricsEndpoints();
  app.MapStorageEndpoints();
  app.MapSecurityEndpoints();
  app.MapConnectorEndpoints();       // R3
  app.MapGeoReplicationEndpoints();  // R3
  app.MapFunctionEndpoints();        // R3
  app.MapKvObjectStoreEndpoints();   // R3
  app.MapQueryEndpoints();           // R3
  app.MapSubscriptionEndpoints();    // R3
  app.MapRateLimitEndpoints();       // R3
  app.MapEncryptionEndpoints();      // R3
  app.MapLineageEndpoints();         // R3
  app.MapAlertEndpoints();           // R3
  app.MapSignalRHubs();
  ```
- [ ] Each module is a `partial` static class in its own file, so `EndpointExtensions` composes them

---

### 14-F — Web.Web Program.cs (Full Wiring)

**File**: `Beep.StreamingEvents.Web.Web/Program.cs`

- [ ] `builder.AddServiceDefaults()`
- [ ] Add Blazor Server: `builder.Services.AddRazorComponents().AddInteractiveServerComponents()`
- [ ] Add MudBlazor: `builder.Services.AddMudServices(config => { config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight; })`
- [ ] Add Fluxor:
  ```csharp
  builder.Services.AddFluxor(options =>
      options.ScanAssemblies(typeof(Program).Assembly)
             .UseReduxDevTools());
  ```
- [ ] Add typed HTTP clients via service discovery:
  ```csharp
  builder.Services.AddHttpClient<IClusterApiClient, ClusterApiClient>(
      client => client.BaseAddress = new Uri("https+http://apiservice"));
  // repeat for each domain client
  ```
- [ ] Add SignalR client: `builder.Services.AddSignalR()`
- [ ] Add `IStreamingHubClient` singleton
- [ ] `app.MapRazorComponents<App>().AddInteractiveServerRenderMode()`
- [ ] `app.MapDefaultEndpoints()`
- [ ] `app.Run()`

---

### 14-G — Named HTTP Client Registration

**Folder**: `Infrastructure/Http/` in `Beep.StreamingEvents.Web.Web`

#### `HttpClientRegistrationExtensions.cs`
- [ ] Static extension `AddBeepHttpClients(this IServiceCollection services)`
- [ ] Registers **all** typed API clients with base address `"https+http://apiservice"` (Aspire service discovery)
- [ ] Adds standard resilience handler to each: `.AddStandardResilienceHandler()`
- [ ] One registration per domain client (19+ R3 domains):
  Cluster, Topic, ConsumerGroup, Producer, Reliability, Schema, Tenant,
  Observability, Storage, Security, Connector, GeoReplication, Function,
  KvObjectStore, Query, Subscription, RateLimit, Encryption, Lineage

---

### 14-H — Health Checks Configuration

**Folder**: `Infrastructure/Health/` in `Beep.StreamingEvents.Web.ApiService`

#### `BeepHealthChecks.cs`
- [ ] `AddBeepHealthChecks(this IHealthChecksBuilder builder)`
- [ ] Check: `StreamingNodeHealthCheck` — pings `IEventStreamingCoordinator.GetNodeStatus()`
- [ ] Check: `StorageProviderHealthCheck` — verifies active storage provider is connected
- [ ] Check: `ApiKeyStoreHealthCheck` — verifies store is accessible
- [ ] Each check: implements `IHealthCheck`, one class per file

#### `StreamingNodeHealthCheck.cs`
- [ ] `CheckHealthAsync` calls coordinator `GetNodeStatus` with cancellation token
- [ ] Returns `Healthy` if leader/follower nodes > 0, `Degraded` if < quorum, `Unhealthy` if none

---

### 14-I — Launch Profiles

**File**: `Beep.StreamingEvents.Web.AppHost/Properties/launchSettings.json`
- [ ] Profile `"https"`: `applicationUrl = "https://localhost:17101;http://localhost:15101"`
- [ ] Profile `"http"`: `applicationUrl = "http://localhost:15101"`
- [ ] Both profiles set `ASPIRE_ALLOW_UNSECURED_TRANSPORT=true` for local dev
- [ ] `DOTNET_DASHBOARD_OTLP_HTTP_ENDPOINT_URL` for Aspire dashboard

---

### 14-J — Aspire Manifest Generation

**File**: `Beep.StreamingEvents.Web.AppHost/manifest.json` (auto-generated)
- [ ] Run `dotnet run --project AppHost --publisher manifest --output-path ./manifest.json` to verify
- [ ] Confirm all services appear in manifest with correct resource names
- [ ] Verify Redis and Postgres resources appear (if enabled)

---

### 14-K — Constants and Configuration Keys

**Folder**: `Constants/` in `Beep.StreamingEvents.Web.ApiService`

#### `ConfigurationKeys.cs`
- [ ] Static class, all configuration key strings as `const string`
- [ ] `Streaming.ConfigPath = "Streaming:ConfigPath"`
- [ ] `Auth.Mode = "Auth:Mode"`
- [ ] `Auth.Authority = "Auth:Authority"`
- [ ] `Auth.ClientId = "Auth:ClientId"`
- [ ] `Auth.JwtSecret = "Auth:JwtSecret"`
- [ ] `Cors.AllowedOrigins = "Cors:AllowedOrigins"`

> **Note**: `ApiRouteConstants` (24 route prefixes) is already in `Web.Contracts`.
> Do **not** create a duplicate `ApiRoutes.cs` here; import from
> `Beep.StreamingEvents.Web.Contracts.ApiRouteConstants`.

---

## Verification Criteria

- [ ] `dotnet run --project AppHost` starts both ApiService and Web.Web without errors
- [ ] Aspire dashboard at `localhost:18888` shows both services healthy
- [ ] Web.Web can reach ApiService through service discovery URL `https+http://apiservice`
- [ ] `/health` and `/alive` return 200 on both services
- [ ] Prometheus `/metrics` endpoint reachable from Aspire dashboard
- [ ] Environment variable `Streaming:ConfigPath` correctly injected into ApiService
- [ ] OpenAPI UI accessible at APIService `/scalar` or `/swagger` in dev mode
- [ ] All typed HTTP clients registered with resilience handler
- [ ] Manifest generates cleanly with `--publisher manifest`

---

## File Checklist

```
Beep.StreamingEvents.Web.AppHost/
  Program.cs
  appsettings.json
  appsettings.Development.json
  Properties/launchSettings.json

Beep.StreamingEvents.Web.ServiceDefaults/
  Extensions.cs

Beep.StreamingEvents.Web.ApiService/
  Program.cs
  Endpoints/EndpointExtensions.cs
  Infrastructure/Health/
    BeepHealthChecks.cs
    StreamingNodeHealthCheck.cs
    StorageProviderHealthCheck.cs
    ApiKeyStoreHealthCheck.cs
  Constants/
    ConfigurationKeys.cs
    ApiRoutes.cs

Beep.StreamingEvents.Web.Web/
  Program.cs
  Infrastructure/Http/
    HttpClientRegistrationExtensions.cs
```

---

*← [Phase 13 — Security](Phase-13-Security.md) | [Phase 15 — Real-Time SignalR](Phase-15-RealTimeSignalR.md) →*
