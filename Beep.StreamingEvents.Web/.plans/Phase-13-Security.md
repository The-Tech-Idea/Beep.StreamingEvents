# Phase 13 — Security

> **Goal**: Wire authentication (OIDC or local JWT), role-based authorization, per-tenant access policies,
> API key management, audit log viewer, and security settings page.  
> **Reference**: Kafka ACLs / Confluent RBAC / Redpanda security console.  
> **Depends on**: Phase 00 (AppHost wiring), Phase 02 (API pipeline), Phase 10 (Tenants).

---

## R3 Alignment Notes

> **Auth infrastructure already built in core** — The following are implemented and
> should be **wired**, not recreated:
> - `OidcTokenValidator` — validates OIDC tokens against configured authority
> - `StreamAuthMiddleware` — ASP.NET middleware for auth pipeline
> - `StreamingAdminSecurityService` — central security orchestration
> - **4 stores**: `IApiKeyStore`, `IUserStore`, `IAuditLogStore`, `IAuthConfigStore`
> - `AesGcmEncryptionProvider` / `IKeyStore` / `IKeyProtector` — secret protection
> - `AuthMode` constants (`None`, `Jwt`, `Oidc`)
> - Token revocation with caching, audit logging on all mutations
>
> **Core DTOs** — Use from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`:
> `SecurityDtos` — `AuthConfigDto`, `UserDto`, `ApiKeyDto`, `AuditLogEntryDto`, `RoleDto`.
>
> **New admin methods** (IStreamingAdminService):
> - `GetAuthConfigAsync(ct)` / `UpdateAuthConfigAsync(dto, ct)`
> - `ListUsersAsync(ct)` / `AssignRoleAsync(dto, ct)` / `RevokeAccessAsync(principalId, ct)`
> - `ListApiKeysAsync(ct)` / `GenerateApiKeyAsync(dto, ct)` / `RevokeApiKeyAsync(id, ct)`
> - `GetAuditLogsAsync(filter, page, pageSize, ct)` / `ExportAuditLogAsync(filter, ct)`
>
> **No CQRS** — Endpoints call `IStreamingAdminService` directly (see Phase 02).

---

## UI Wireframe

```
Security
══════════════════════════════════════════════════════════════
[🔐 Auth Config] [👥 Users & Roles] [🔑 API Keys] [📋 Audit Log]

─── Auth Configuration ──────────────────────────────────────
Mode: [OIDC ▼]   Provider: [Keycloak ▼]
Authority URL:   https://auth.example.com/realms/beep
Client ID:       beep-admin
[Test Connection]  Status: ✓ Connected

─── Users & Roles ───────────────────────────────────────────
User / Principal    Roles                 Tenants       Actions
admin@example.com   Admin                 All            [⋮]
app-svc-account     Producer, Consumer    tenant-alpha   [⋮]
readonly-user       Viewer                All            [⋮]

─── API Keys ────────────────────────────────────────────────
Key ID          Description        Expiry       Scopes     Actions
key-001         CI/CD pipeline     Never        Read/Write  [Revoke]
key-002         Monitor service    2026-12-31   Read        [Revoke]
                                           [+ Generate Key]

─── Audit Log ───────────────────────────────────────────────
Time               User           Action         Resource    Result
2026-03-27 10:23   admin          DELETE_TOPIC    orders      OK
2026-03-27 10:18   app-svc        PRODUCE         payments    OK
2026-03-27 09:55   admin          RESET_OFFSET    grp-main    OK
```

---

## TODO Checklist

### 13-A — Auth Configuration Page

**Folder**: `Components/Pages/Security/`

#### `AuthConfigPage.razor`
- [ ] `@page "/security/auth"`
- [ ] Mode selector: Local JWT / OIDC / None (development)
- [ ] OIDC fields (shown when OIDC selected): Authority URL, Client ID, Client Secret (masked), Scopes
- [ ] Local JWT fields: Secret Key (masked), Issuer, Audience, Token Expiry minutes
- [ ] `[Test Connection]` button with status feedback
- [ ] `[Save Config]` button
- [ ] Warning banner when mode is "None" (development only)

#### `AuthConfigPage.razor.cs`
- [ ] `IState<SecurityState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → `LoadAuthConfigAction`
- [ ] `TestConnection()` → dispatch `TestAuthConnectionQuery`
- [ ] `SaveConfig()` → dispatch `UpdateAuthConfigCommand`

---

### 13-B — Users & Roles Page

**Folder**: `Components/Pages/Security/`

#### `UsersRolesPage.razor`
- [ ] `@page "/security/users"`
- [ ] `MudTable`: Principal (email/service name), Assigned Roles (chips), Tenant Scope, Last Login, Actions
- [ ] Actions: Edit Roles, Edit Tenant Scope, Revoke Access
- [ ] `[+ Assign User]` → `AssignUserDialog`
- [ ] Role filter chips: All / Admin / Producer / Consumer / Viewer / Schema-Admin

#### `UsersRolesPage.razor.cs`
- [ ] `OnInitializedAsync` → `LoadUsersAction`
- [ ] `EditUser(string principalId)` → open `AssignUserDialog` in edit mode
- [ ] `RevokeAccess(string principalId)` → confirm, dispatch `RevokeUserAccessCommand`

#### `AssignUserDialog.razor`
- [ ] Principal ID / Email field
- [ ] Roles multi-select: Admin, Producer, Consumer, Viewer, SchemaAdmin, TenantAdmin
- [ ] Tenant Scope: All or specific tenants (multi-select list)
- [ ] `[Cancel]` / `[Assign]`

#### `AssignUserDialog.razor.cs`
- [ ] `UserAssignmentModel Model { get; set; } = new()`
- [ ] Submit → dispatch `AssignUserRoleCommand`

---

### 13-C — API Keys Page

**Folder**: `Components/Pages/Security/`

#### `ApiKeysPage.razor`
- [ ] `@page "/security/api-keys"`
- [ ] `MudTable`: Key ID (truncated), Description, Expiry, Scopes (chips), Status, Actions
- [ ] Status: Active (green) / Expired (grey) / Revoked (red)
- [ ] `[+ Generate Key]` → `GenerateApiKeyDialog`
- [ ] `[Revoke]` per row → confirm dialog, dispatch `RevokeApiKeyCommand`
- [ ] Key is shown in full only once at generation time (copy-to-clipboard)

#### `ApiKeysPage.razor.cs`
- [ ] `OnInitializedAsync` → `LoadApiKeysAction`
- [ ] `GenerateKey()` → open `GenerateApiKeyDialog`
- [ ] `RevokeKey(string keyId)` → confirm, dispatch `RevokeApiKeyCommand`

#### `GenerateApiKeyDialog.razor`
- [ ] Description field
- [ ] Scopes: Read / Write / Admin (multi-select checkboxes)
- [ ] Tenant Scope: All / Selected
- [ ] Expiry: Never / Date picker
- [ ] On generate success: **show full key once** in monospace with copy button — warn it won't be shown again

#### `GenerateApiKeyDialog.razor.cs`
- [ ] `GenerateApiKeyModel Model { get; set; } = new()`
- [ ] `string? GeneratedKey { get; set; }` — set from API response
- [ ] `bool KeyGenerated => GeneratedKey is not null`
- [ ] `CopyToClipboard()` → `IJSRuntime` interop call

---

### 13-D — Audit Log Page

**Folder**: `Components/Pages/Security/`

#### `AuditLogPage.razor`
- [ ] `@page "/security/audit"`
- [ ] Filters: Time Range, User/Principal, Action Type, Resource, Result (Success/Failure)
- [ ] `MudTable` with server-side pagination: Timestamp, User, Action, Resource, Tenant, IP Address, Result
- [ ] Export to CSV button
- [ ] Expand row for full event details (request body, trace ID)

#### `AuditLogPage.razor.cs`
- [ ] `AuditLogFilter Filter { get; set; } = new()`
- [ ] `OnFilterChanged` → dispatch `LoadAuditLogsAction(Filter)`
- [ ] `ExportCsv()` → dispatch `ExportAuditLogCommand` → download link

---

### 13-E — Authorization Policies (ApiService — wire existing core)

> **R3 change**: `StreamingAdminSecurityService` and stores are already in core.
> This section wires them into the ASP.NET pipeline rather than creating from scratch.

**Folder**: `Authorization/` in `Beep.StreamingEvents.Web.ApiService`

#### `BeepAuthorizationPolicies.cs`
- [ ] Static class defining policy names as constants (same as before)
- [ ] `AdminOnly`, `ProducerOrAdmin`, `ConsumerOrAbove`, `ViewerOrAbove`, `SchemaAdminOrAdmin`
- [ ] `TenantAdminScope(string tenantId)`

#### `BeepClaimsPolicyBuilder.cs`
- [ ] Extension method `AddBeepAuthorizationPolicies(this IServiceCollection services)`
- [ ] Registers all policies from `BeepAuthorizationPolicies`

#### `TenantScopeRequirement.cs` + `TenantScopeHandler.cs`
- [ ] `IAuthorizationRequirement` + `AuthorizationHandler<TenantScopeRequirement>`
- [ ] Validates `tenant` claim in JWT against requested resource tenant

---

### 13-F — JWT / OIDC Middleware Wiring (wire existing core)

> **R3 change**: `OidcTokenValidator` and `StreamAuthMiddleware` already exist in core.
> This section configures the ASP.NET auth pipeline to use them.

**Folder**: `Infrastructure/Auth/` in `Beep.StreamingEvents.Web.ApiService`

#### `AuthServiceExtensions.cs`
- [ ] `AddBeepAuthentication(this IServiceCollection services, IConfiguration config)`
- [ ] Reads `Auth:Mode` from config (uses core `AuthMode` constants)
- [ ] JWT mode: configures `AddAuthentication(JwtBearer)` using core's signing key config
- [ ] OIDC mode: delegates to core's `OidcTokenValidator` for token validation
- [ ] None mode: no-op (development shortcut)
- [ ] Registers `IApiKeyStore` from core’s in-memory or persistent impl

#### `ApiKeyAuthenticationHandler.cs`
- [ ] `AuthenticationHandler<ApiKeyAuthenticationOptions>`
- [ ] Reads `X-Api-Key` header, validates against core’s `IApiKeyStore`
- [ ] Populates `ClaimsPrincipal` with scopes and tenant from stored key record

#### `ApiKeyAuthenticationOptions.cs`
- [ ] `SchemeNameHeader = "X-Api-Key"` — scheme name constant

---

### 13-G — API Endpoints (ApiService)

**Folder**: `Endpoints/` in `Beep.StreamingEvents.Web.ApiService`

#### `SecurityEndpoints.cs` (partial)
- [ ] `GET  /api/security/auth-config`          → `admin.GetAuthConfigAsync(ct)` `[Authorize(AdminOnly)]`
- [ ] `PUT  /api/security/auth-config`          → `admin.UpdateAuthConfigAsync(dto, ct)` `[Authorize(AdminOnly)]`
- [ ] `POST /api/security/auth/test`            → `admin.TestAuthConnectionAsync(ct)`
- [ ] `GET  /api/security/users`               → `admin.ListUsersAsync(ct)` `[Authorize(AdminOnly)]`
- [ ] `POST /api/security/users`               → `admin.AssignRoleAsync(dto, ct)`
- [ ] `DELETE /api/security/users/{principalId}` → `admin.RevokeAccessAsync(principalId, ct)`
- [ ] `GET  /api/security/api-keys`            → `admin.ListApiKeysAsync(ct)`
- [ ] `POST /api/security/api-keys`            → `admin.GenerateApiKeyAsync(dto, ct)`
- [ ] `DELETE /api/security/api-keys/{id}`      → `admin.RevokeApiKeyAsync(id, ct)`
- [ ] `GET  /api/security/audit`               → `admin.GetAuditLogsAsync(filter, page, pageSize, ct)` (paginated)
- [ ] `POST /api/security/audit/export`        → `admin.ExportAuditLogAsync(filter, ct)`
- [ ] All endpoints return `OperationResult<T>` from core

---

### ~~13-H — CQRS Handlers~~ (REMOVED — R3)

> **R3 change**: No CQRS/MediatR. Endpoints in `SecurityEndpoints.cs` call
> `IStreamingAdminService` methods directly. All command/query handler files
> are eliminated.

---

### 13-I — Audit Interceptor (ApiService — wire existing core)

> **R3 change**: `IAuditLogStore` already exists in core. This wires it into
> the ASP.NET endpoint filter pipeline.

**Folder**: `Infrastructure/Audit/` in `Beep.StreamingEvents.Web.ApiService`

#### `AuditLoggingFilter.cs`
- [ ] `IEndpointFilter` applied to write endpoints
- [ ] Records: timestamp, principal, action name, resource, result, client IP
- [ ] Writes to core’s `IAuditLogStore` (already registered)

---

### 13-J — Fluxor State (Web.Web)

**Folder**: `Store/Security/`

#### `SecurityState.cs`
- [ ] `record SecurityState(AuthConfigViewModel? AuthConfig, ImmutableList<UserAssignmentViewModel> Users, ImmutableList<ApiKeyViewModel> ApiKeys, ImmutableList<AuditLogEntryViewModel> AuditLog, int AuditLogTotalCount, bool IsLoading, string? Error, string? GeneratedApiKey)`

#### `SecurityActions.cs`
- [ ] `LoadAuthConfigAction`, `LoadAuthConfigSuccessAction`
- [ ] `UpdateAuthConfigAction`, `TestAuthConnectionAction`
- [ ] `LoadUsersAction`, `LoadUsersSuccessAction`
- [ ] `AssignUserRoleAction`, `RevokeUserAccessAction`
- [ ] `LoadApiKeysAction`, `LoadApiKeysSuccessAction`
- [ ] `GenerateApiKeyAction`, `GenerateApiKeySuccessAction` (carries generated key)
- [ ] `RevokeApiKeyAction`
- [ ] `LoadAuditLogsAction`, `LoadAuditLogsSuccessAction`
- [ ] `ExportAuditLogAction`
- [ ] `ClearGeneratedApiKeyAction` — clears transient key from state

#### `SecurityReducers.cs` + `SecurityEffects.cs`
#### `ISecurityApiClient.cs` + `SecurityApiClient.cs`

---

### 13-K — Domain Models (Web.Web — form models only)

> **R3 change**: Core DTOs (`AuthConfigDto`, `UserDto`, `ApiKeyDto`, `AuditLogEntryDto`,
> `RoleDto`) exist in `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`.
> Only create web-only form models.

**Folder**: `Models/Security/` in `Beep.StreamingEvents.Web.Web`

- [ ] `UserAssignmentFormModel.cs` — `PrincipalId`, `Roles[]`, `TenantScope[]`
- [ ] `GenerateApiKeyFormModel.cs` — `Description`, `Scopes[]`, `TenantScope`, `ExpiresAt`
- [ ] `AuditLogFilterFormModel.cs` — `From`, `To`, `Principal`, `Action`, `Result`

---

## Verification Criteria

- [ ] Auth config page saves and reloads correctly; test connection returns status
- [ ] OIDC mode: Blazor redirect to OIDC provider for unauthenticated access
- [ ] API key header auth: request with `X-Api-Key` returns 200 for valid key, 401 for invalid
- [ ] All admin page routes require `Admin` role — return 401/403 when unauthorized
- [ ] Generated API key shows exactly once in the dialog, then only truncated ID appears in table
- [ ] Audit log records every write operation (topic delete, offset reset, tenant create, etc.)
- [ ] Audit log CSV export downloads file with correct columns
- [ ] Tenant scope policy rejects cross-tenant requests (403)
- [ ] One class per file; no sensitive data logged (secrets masked)

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/Security/
    AuthConfigPage.razor / .razor.cs
    UsersRolesPage.razor / .razor.cs
    AssignUserDialog.razor / .razor.cs
    ApiKeysPage.razor / .razor.cs
    GenerateApiKeyDialog.razor / .razor.cs
    AuditLogPage.razor / .razor.cs
  Store/Security/
    SecurityState.cs / SecurityFeature.cs
    SecurityActions.cs
    SecurityReducers.cs / SecurityEffects.cs
    ISecurityApiClient.cs / SecurityApiClient.cs
  Models/Security/
    AuthConfigViewModel.cs
    UserAssignmentViewModel.cs
    ApiKeyViewModel.cs
    AuditLogEntryViewModel.cs
    AuditLogFilter.cs
    UserAssignmentModel.cs
    GenerateApiKeyModel.cs

Beep.StreamingEvents.Web.ApiService/
  Authorization/
    BeepAuthorizationPolicies.cs
    BeepClaimsPolicyBuilder.cs
    TenantScopeRequirement.cs
    TenantScopeHandler.cs
  Infrastructure/Auth/
    AuthServiceExtensions.cs
    ApiKeyAuthenticationHandler.cs
    ApiKeyAuthenticationOptions.cs
  Infrastructure/Audit/
    AuditLoggingFilter.cs
    IAuditLogStore.cs
    InMemoryAuditLogStore.cs
  Endpoints/
    SecurityEndpoints.cs
  CQRS/Security/
    Queries/ (5 handler files)
    Commands/ (5 handler files)
```

---

*← [Phase 12 — Storage Admin](Phase-12-StorageAdmin.md) | [Phase 14 — Aspire Orchestration](Phase-14-AspireOrchestration.md) →*
