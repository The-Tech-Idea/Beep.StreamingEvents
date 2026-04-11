---
help_file: admin-setup.html
---

# Beep Streaming Web — Admin Setup & Persistence Guide

> Covers the first-run setup wizard, provider-backed admin persistence
> (`AdminPersistence:Provider` = `sqlite` or `json`), admin user management,
> JWT + PBKDF2-based authentication, refresh-token rotation, account lockout,
> and audit log pruning for the Beep Streaming Web admin panel.

---

## 1. Overview

On first launch the ApiService detects that no admin account exists and places
itself in **setup mode**. The Blazor frontend redirects every `/admin/*` request
to the four-step setup wizard. Once the wizard is finalised the flag
`AdminSetupState.IsComplete = true` is persisted and normal admin login resumes.

**Key components:**

| Component | Location | Purpose |
|-----------|----------|---------|
| `SqliteAdminDbContext` / `JsonAdminDbContext` | `Administration/Db/` | Admin persistence backend selected by `AdminPersistence:Provider` |
| `AdminSetupService` | `Administration/Services/` | Wizard step validation & finalisation |
| `AdminLoginService` | `Administration/Services/` | JWT issuance, refresh rotation, lockout |
| `AdminPasswordHasher` | `Administration/Services/` | PBKDF2-SHA512 via `IPasswordHasher<AdminUser>` |
| `AuditLogPruningService` | `Administration/Services/` | Background pruning every 24 hours |
| `SetupEndpoints` | `Endpoints/` | `/api/admin/setup/*` minimal API routes |
| `AdminAuthEndpoints` | `Endpoints/` | `/api/admin/auth/*` minimal API routes |
| `AdminAuthService` | Web.Web `Infrastructure/Auth/` | Blazor scoped service; JWT in sessionStorage |
| Setup wizard pages | Web.Web `Components/Pages/Setup/` | `WizardStep1–4.razor` + `SetupLayout.razor` |
| Login/Logout pages | Web.Web `Components/Pages/Auth/` | `LoginPage.razor`, `LogoutPage.razor` |

---

## 2. Persistence Backends

`AdminPersistence:Provider` selects the backend used by the ApiService admin
stores and setup wizard.

- `sqlite` uses `AdminPersistence:SqlitePath` and keeps the existing SQLite
  schema, WAL mode, and foreign-key enforcement.
- `json` uses `AdminPersistence:JsonPath` when set, otherwise it derives a
  sibling `.json` file from `AdminPersistence:SqlitePath`.

When `sqlite` is selected, the database is created at `./beep-admin/admin.db`
(configurable via `AdminPersistence:SqlitePath`). WAL mode and foreign-key
enforcement are set via `PRAGMA` on every connection.

## 3. SQLite Schema

```sql
-- Setup state (singleton row)
CREATE TABLE IF NOT EXISTS admin_setup_state (
    id           TEXT PRIMARY KEY,   -- always "singleton"
    is_complete  INTEGER NOT NULL DEFAULT 0,
    completed_at TEXT,
    schema_version INTEGER NOT NULL DEFAULT 1,
    auth_mode    TEXT,
    db_provider  TEXT,
    db_path      TEXT,
    jwt_secret   TEXT,
    oidc_authority  TEXT,
    oidc_client_id  TEXT
);

-- Admin users
CREATE TABLE IF NOT EXISTS admin_users (
    id                     TEXT PRIMARY KEY,
    email                  TEXT NOT NULL UNIQUE,
    display_name           TEXT NOT NULL,
    password_hash          TEXT NOT NULL,
    role                   TEXT NOT NULL DEFAULT 'admin',
    is_active              INTEGER NOT NULL DEFAULT 1,
    created_at             TEXT NOT NULL,
    last_login_at          TEXT,
    failed_login_attempts  INTEGER NOT NULL DEFAULT 0,
    locked_until           TEXT
);

-- Refresh tokens
CREATE TABLE IF NOT EXISTS admin_refresh_tokens (
    id          TEXT PRIMARY KEY,
    user_id     TEXT NOT NULL REFERENCES admin_users(id) ON DELETE CASCADE,
    token_hash  TEXT NOT NULL UNIQUE,
    expires_at  TEXT NOT NULL,
    is_revoked  INTEGER NOT NULL DEFAULT 0
);

-- API keys
CREATE TABLE IF NOT EXISTS api_keys (
    id          TEXT PRIMARY KEY,
    name        TEXT NOT NULL,
    key_hash    TEXT NOT NULL UNIQUE,
    created_at  TEXT NOT NULL,
    expires_at  TEXT,
    is_active   INTEGER NOT NULL DEFAULT 1
);

-- Audit log
CREATE TABLE IF NOT EXISTS audit_log (
    id          TEXT PRIMARY KEY,
    timestamp   TEXT NOT NULL,
    user_id     TEXT,
    action      TEXT NOT NULL,
    resource    TEXT,
    detail      TEXT,
    ip_address  TEXT,
    success     INTEGER NOT NULL DEFAULT 1
);

-- Auth configuration
CREATE TABLE IF NOT EXISTS auth_config (
    key   TEXT PRIMARY KEY,
    value TEXT NOT NULL
);
```

---

## 3. First-Run Setup Wizard

The wizard consists of four steps exposed via `SetupEndpoints`:

### Step 1 — Storage Provider

`POST /api/admin/setup/step1`

```json
{
  "dbProvider": "sqlite",
  "dbPath": "./beep-admin/admin.db"
}
```

- `dbProvider` must be `"sqlite"` or `"json"`.
- `dbPath` is optional; defaults applied if omitted.

### Step 2 — Admin Account

`POST /api/admin/setup/step2`

```json
{
  "email": "admin@example.com",
  "displayName": "Platform Admin",
  "password": "Str0ng!Password"
}
```

Password policy (enforced by `AdminPasswordHasher.MeetsPolicy`):

| Rule | Value |
|------|-------|
| Minimum length | 10 characters |
| Maximum length | 128 characters |
| Requires uppercase | ✅ |
| Requires lowercase | ✅ |
| Requires digit | ✅ |
| Requires special character | ✅ |

### Step 3 — Auth Mode

`POST /api/admin/setup/step3`

```json
{
  "authMode": "local",
  "jwtSecret": "your-32-plus-char-secret"
}
```

`authMode` options:

| Mode | Description |
|------|-------------|
| `local` | PBKDF2 password + JWT. Requires `jwtSecret` (≥ 32 chars). |
| `oidc` | Delegate to OIDC provider. Requires `oidcAuthority` + `oidcClientId`. |
| `apikey` | API key–only access (useful for CI/CD pipelines). |

### Step 4 — Review & Finalise

`GET  /api/admin/setup/summary` — returns `WizardStep4Summary` with all chosen settings.

`POST /api/admin/setup/finalize` — validates completeness (≥ 1 user, auth mode set) and marks `IsComplete = true`.

### Status Check

`GET /api/admin/setup/status` → `{ "isComplete": bool }`

All setup endpoints are `.AllowAnonymous()` — they are only active before setup is complete.

---

## 4. Authentication

### Login

`POST /api/admin/auth/login`

```json
{ "email": "admin@example.com", "password": "Str0ng!Password" }
```

Returns on success:

```json
{ "accessToken": "<JWT>", "expiresInSeconds": 3600 }
```

Sets an HttpOnly refresh cookie:

```
Set-Cookie: beep_admin_rt=<base64url>; HttpOnly; Secure; SameSite=Strict;
            Path=/api/admin/auth; Max-Age=604800
```

### JWT Claims

| Claim | Value |
|-------|-------|
| `sub` | Admin user ID |
| `email` | Email address |
| `name` | Display name |
| `role` | `admin` \| `operator` \| `viewer` |
| `jti` | Unique token ID |
| Issuer / Audience | `beep-admin` |
| Expiry | 60 minutes |

Signing: HMAC-SHA256 using `AdminAuth:JwtSecret` from config (or from `admin_setup_state.jwt_secret`).

### Token Refresh

`POST /api/admin/auth/refresh`  (cookie-carried refresh token, no body required)

Rotates the refresh token on every call — old token is revoked immediately.
Returns a new `{ "accessToken": "<JWT>", "expiresInSeconds": 3600 }`.

### Logout

`POST /api/admin/auth/logout`  (requires `AdminPolicy`)

Revokes the current refresh token and deletes the cookie.

### Account Lockout

| Parameter | Value |
|-----------|-------|
| Failed attempts before lockout | 5 |
| Lockout duration | 15 minutes |
| Storage | `admin_users.failed_login_attempts` + `admin_users.locked_until` |

---

## 5. Blazor Admin Auth Service

`AdminAuthService` (scoped, per Blazor circuit) orchestrates auth state in the
Blazor Server frontend.

```csharp
// Initialise on page load — reads sessionStorage or attempts silent refresh
await AdminAuth.InitAsync();

// Redirect to setup wizard if first run
await AdminAuth.EnsureSetupAsync();

// Redirect to /admin/login if not authenticated
AdminAuth.EnsureAuthenticated();

// Get current access token (auto-refreshes if expiring within 1 minute)
string token = await AdminAuth.GetAccessTokenAsync();

// Properties
bool isAuth   = AdminAuth.IsAuthenticated;
string? name  = AdminAuth.DisplayName;

// Raised whenever login state changes (subscribe in layouts)
AdminAuth.AuthStateChanged += () => InvokeAsync(StateHasChanged);
```

JWT is stored in browser `sessionStorage` under key `"beep_admin_at"`.  The
refresh cookie is HttpOnly — it is never accessible from JavaScript.

---

## 6. Audit Log Pruning

`AuditLogPruningService` runs as a `BackgroundService`:

- Fires once on startup, then every **24 hours**.
- Deletes rows from `audit_log` older than `AdminPersistence:AuditLogRetentionDays`
  (default **90 days**, dev default **30 days**).

---

## 7. Configuration Reference

**`appsettings.json` (ApiService)**

```json
{
  "AdminPersistence": {
    "Provider": "sqlite",
    "SqlitePath": "./beep-admin/admin.db",
    "JsonPath": "./beep-admin/admin.json",
    "AuditLogRetentionDays": 90
  },
  "AdminAuth": {
    "JwtSecret": ""
  }
}
```

**`appsettings.Development.json`**

```json
{
  "AdminPersistence": {
    "Provider": "sqlite",
    "SqlitePath": "./beep-admin/dev-admin.db",
    "JsonPath": "./beep-admin/dev-admin.json",
    "AuditLogRetentionDays": 30
  },
  "AdminAuth": {
    "JwtSecret": "dev-only-secret-32-chars-minimum!!"
  }
}
```

> ⚠️ Never commit a production `JwtSecret` value.  Set it via environment
> variable or a secrets manager in production:
> ```
> AdminAuth__JwtSecret=<your-secret>
> ```

---

## 8. Authorization Policy

The `"AdminPolicy"` ASP.NET Core authorization policy is registered on the
ApiService.  All protected admin routes require this policy.

```csharp
options.AddPolicy("AdminPolicy", policy =>
    policy.AddAuthenticationSchemes("AdminJwt")
          .RequireAuthenticatedUser()
          .RequireRole("admin", "operator"));
```

Viewer-role users can access read-only endpoints but cannot perform mutations.

---

## 9. API Key Store

`PersistentApiKeyStore` generates 32-byte random keys, stores only the
SHA-256 hash in `api_keys`, and validates by hashing the presented key before
comparing.  Keys are never stored or logged in plain text.

Generate a key:

```http
POST /api/admin/apikeys
Authorization: Bearer <JWT>

{ "name": "my-ci-key", "expiresAt": "2027-01-01T00:00:00Z" }
```

Response:

```json
{
  "id": "...",
  "name": "my-ci-key",
  "key": "<plain-text — shown only once>"
}
```

---

## 10. Roles Reference

| Role | Constant | Capabilities |
|------|----------|-------------|
| `admin` | `AdminRoles.Admin` | Full access — all mutations, user management, setup |
| `operator` | `AdminRoles.Operator` | Operational mutations — produce, replay, reset offsets |
| `viewer` | `AdminRoles.Viewer` | Read-only — dashboards, metrics, topic browse |
