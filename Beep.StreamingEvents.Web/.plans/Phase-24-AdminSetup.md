# Phase 24 — Admin Persistence & First-Run Setup Wizard

> **Goal**: Replace all `InMemory*` admin stores with durable **SQLite** (primary) or
> **JSON-file** (fallback) implementations. Guard every page with a required first-run
> wizard that creates the initial admin account and configures authentication before
> the admin UI is accessible. Passwords are stored with **PBKDF2-SHA512** (OWASP-compliant)
> using ASP.NET Core's built-in `IPasswordHasher<T>` — zero extra packages required.
>
> **Reference UX model**: Grafana first-run wizard · Redpanda Console bootstrap ·
> Portainer initial setup.
>
> **Security model**: OWASP Top-10 aligned — no plain-text credentials, HttpOnly
> cookies, anti-forgery tokens, login rate-limiting, account lockout.
>
> **Depends on**: Phase 00–16 (complete), Phase 13 (security wiring), Phase 14 (AppHost).

---

## Why This Phase Matters

The current state of the API service has these problems:

| Store | Current implementation | Problem |
|-------|----------------------|---------|
| `IUserStore` | `InMemoryUserStore` | Lost on every restart |
| `IApiKeyStore` | `InMemoryApiKeyStore` | Lost on every restart |
| `IAuditLogStore` | `InMemoryAuditLogStore` | Lost on every restart |
| `IAuthConfigStore` | `InMemoryAuthConfigStore` | Lost on every restart |
| Admin users | None | No admin account exists — anyone can access the UI |
| Auth mode | Hardcoded disabled | No login flow |

This phase fixes all of it.

---

## Architecture Overview

```
┌─────────────────────────────────────────────────────────────────────┐
│  Browser Request                                                       │
│                                                                       │
│  1. Blazor Server receives request                                     │
│  2. SetupGuardMiddleware (Web.Web) calls GET /api/admin/setup/status  │
│     ├─ Not complete → redirect to /setup/step-1                       │
│     └─ Complete, not logged in → redirect to /login                   │
│  3. Setup wizard POSTs to /api/admin/setup/* (unauthenticated)        │
│  4. Login posts to /api/admin/auth/login → HttpOnly JWT cookie         │
│  5. Subsequent requests carry cookie → validated per-request          │
└─────────────────────────────────────────────────────────────────────┘

Storage decision tree
─────────────────────
appsettings.json → "AdminPersistence:Provider"
  │
  ├─ "sqlite"  (default) → beep-admin.db via ADO.NET + Microsoft.Data.Sqlite
  └─ "json"              → ./beep-admin/*.json  (dev/minimal environments)

Password security
─────────────────
IPasswordHasher<AdminUser>  (ships with Microsoft.AspNetCore.Identity — version-2 format)
  → PBKDF2 · HMAC-SHA512 · 210,000 iterations · 128-bit salt · 256-bit output
  → OWASP 2023-compliant, no extra NuGet required

Admin JWT (local auth mode)
───────────────────────────
HS256 JWT · 1-hour expiry · stored in HttpOnly Secure SameSite=Strict cookie
Refresh token (opaque GUID) · 7-day expiry · stored separately in second HttpOnly cookie
Refresh token row in DB: can be revoked individually
```

---

## Data Model

### `AdminUser`
```csharp
public sealed record AdminUser
{
    public string   Id                  { get; init; } = Guid.NewGuid().ToString();
    public string   Email               { get; init; } = "";     // lowercase, unique
    public string   DisplayName         { get; init; } = "";
    public string   PasswordHash        { get; init; } = "";     // PBKDF2-SHA512 via IPasswordHasher
    public string   Role                { get; init; } = Roles.Viewer;
    public bool     IsActive            { get; init; } = true;
    public DateTime CreatedAt           { get; init; } = DateTime.UtcNow;
    public DateTime? LastLoginAt        { get; set;  }
    public int      FailedLoginAttempts { get; set;  }           // lockout counter
    public DateTime? LockedUntil        { get; set;  }           // null = not locked
}

public static class Roles
{
    public const string Admin    = "admin";
    public const string Operator = "operator";   // can mutate topics/consumers
    public const string Viewer   = "viewer";     // read-only
}
```

### `AdminSetupState`
```csharp
public sealed record AdminSetupState
{
    public bool     IsComplete    { get; init; }
    public DateTime? CompletedAt  { get; init; }
    public string   SchemaVersion { get; init; } = "1";
    public string   AuthMode      { get; init; } = AuthModes.Local; // "local"|"oidc"|"apikey"
    public string   DbProvider    { get; init; } = "sqlite";        // "sqlite"|"json"
    public string   DbPath        { get; init; } = "./beep-admin/admin.db";
}

public static class AuthModes
{
    public const string Local   = "local";   // local users + JWT cookies
    public const string Oidc    = "oidc";    // delegate to OIDC provider
    public const string ApiKey  = "apikey";  // API keys only (dev)
}
```

### `AdminRefreshToken`
```csharp
public sealed record AdminRefreshToken
{
    public string   Id        { get; init; } = Guid.NewGuid().ToString();
    public string   UserId    { get; init; } = "";
    public string   TokenHash { get; init; } = ""; // SHA-256 of the opaque token
    public DateTime ExpiresAt { get; init; }
    public bool     IsRevoked { get; init; }
}
```

### SQLite schema (3 tables + 2 from existing stores)
```sql
-- Bootstrapped in IAdminDbContext.EnsureCreatedAsync()
CREATE TABLE IF NOT EXISTS admin_setup_state (
    id            TEXT PRIMARY KEY DEFAULT 'singleton',
    is_complete   INTEGER NOT NULL DEFAULT 0,
    completed_at  TEXT,
    schema_ver    TEXT NOT NULL DEFAULT '1',
    auth_mode     TEXT NOT NULL DEFAULT 'local',
    db_provider   TEXT NOT NULL DEFAULT 'sqlite',
    db_path       TEXT NOT NULL DEFAULT './beep-admin/admin.db'
);

CREATE TABLE IF NOT EXISTS admin_users (
    id                    TEXT PRIMARY KEY,
    email                 TEXT NOT NULL UNIQUE,
    display_name          TEXT NOT NULL,
    password_hash         TEXT NOT NULL,
    role                  TEXT NOT NULL DEFAULT 'viewer',
    is_active             INTEGER NOT NULL DEFAULT 1,
    created_at            TEXT NOT NULL,
    last_login_at         TEXT,
    failed_login_attempts INTEGER NOT NULL DEFAULT 0,
    locked_until          TEXT
);

CREATE TABLE IF NOT EXISTS admin_refresh_tokens (
    id         TEXT PRIMARY KEY,
    user_id    TEXT NOT NULL REFERENCES admin_users(id) ON DELETE CASCADE,
    token_hash TEXT NOT NULL UNIQUE,
    expires_at TEXT NOT NULL,
    is_revoked INTEGER NOT NULL DEFAULT 0
);

-- Replaces InMemoryApiKeyStore
CREATE TABLE IF NOT EXISTS api_keys (
    id          TEXT PRIMARY KEY,
    name        TEXT NOT NULL,
    key_prefix  TEXT NOT NULL,
    key_hash    TEXT NOT NULL UNIQUE,
    scopes      TEXT NOT NULL DEFAULT '[]',
    created_by  TEXT,
    created_at  TEXT NOT NULL,
    expires_at  TEXT,
    is_revoked  INTEGER NOT NULL DEFAULT 0
);

-- Replaces InMemoryAuditLogStore
CREATE TABLE IF NOT EXISTS audit_log (
    id          TEXT PRIMARY KEY,
    timestamp   TEXT NOT NULL,
    user_id     TEXT,
    action      TEXT NOT NULL,
    resource    TEXT,
    result      TEXT,
    details     TEXT,
    ip_address  TEXT
);
CREATE INDEX IF NOT EXISTS ix_audit_log_timestamp ON audit_log(timestamp DESC);
CREATE INDEX IF NOT EXISTS ix_audit_log_user      ON audit_log(user_id);
```

---

## New Project Files

### `Beep.StreamingEvents.Web.ApiService` — additions

```
ApiService/
└── Administration/
    ├── Db/
    │   ├── IAdminDbContext.cs              ← interface for DB operations
    │   ├── SqliteAdminDbContext.cs         ← ADO.NET SQLite implementation
    │   └── JsonAdminDbContext.cs           ← JSON-file fallback
    ├── Stores/
    │   ├── PersistentUserStore.cs          ← IUserStore with SQLite/JSON backend
    │   ├── PersistentApiKeyStore.cs        ← IApiKeyStore persisted
    │   ├── PersistentAuditLogStore.cs      ← IAuditLogStore persisted
    │   ├── PersistentAuthConfigStore.cs    ← IAuthConfigStore persisted
    │   └── AdminSetupStore.cs              ← IAdminSetupStore (setup state)
    ├── Services/
    │   ├── IAdminSetupService.cs           ← interface
    │   ├── AdminSetupService.cs            ← orchestrates wizard completion
    │   ├── IAdminLoginService.cs           ← interface
    │   ├── AdminLoginService.cs            ← password verify + JWT issue
    │   └── AdminPasswordHasher.cs          ← wraps IPasswordHasher<AdminUser>
    └── Models/
        ├── AdminUser.cs
        ├── AdminSetupState.cs
        ├── AdminRefreshToken.cs
        └── Roles.cs
```

```
ApiService/
├── Endpoints/
│   ├── SetupEndpoints.cs           ← /api/admin/setup/* (unauthenticated)
│   └── AdminAuthEndpoints.cs       ← /api/admin/auth/login|logout|me|refresh
└── Authorization/
    └── SetupGuardFilter.cs         ← IEndpointFilter: blocks admin endpoints until setup complete
```

### `Beep.StreamingEvents.Web.Contracts` — additions

```
Contracts/
├── Admin/
│   ├── IAdminSetupClient.cs        ← typed HTTP client interface
│   ├── IAdminAuthClient.cs         ← typed HTTP client interface
│   ├── SetupDtos.cs                ← DTOs for wizard steps
│   └── LoginDtos.cs                ← LoginRequestDto, LoginResponseDto
```

### `Beep.StreamingEvents.Web.Web` — additions

```
Web/
├── Infrastructure/
│   └── Auth/
│       ├── SetupGuardMiddleware.cs  ← checks setup + auth status, redirects
│       ├── AdminAuthService.cs      ← scoped: current user from JWT cookie
│       └── IAdminAuthService.cs
├── Components/
│   ├── Layout/
│   │   └── SetupLayout.razor        ← minimal full-page layout (no drawer)
│   │   └── SetupLayout.razor.cs
│   └── Pages/
│       ├── Auth/
│       │   ├── LoginPage.razor       ← /login
│       │   ├── LoginPage.razor.cs
│       │   └── LogoutPage.razor      ← /logout (no code-behind needed)
│       └── Setup/
│           ├── SetupGuard.razor      ← /setup (redirects to step-1)
│           ├── WizardStep1.razor     ← /setup/step-1 — create admin account
│           ├── WizardStep1.razor.cs
│           ├── WizardStep2.razor     ← /setup/step-2 — auth mode
│           ├── WizardStep2.razor.cs
│           ├── WizardStep3.razor     ← /setup/step-3 — storage & paths
│           ├── WizardStep3.razor.cs
│           ├── WizardStep4.razor     ← /setup/step-4 — review & complete
│           └── WizardStep4.razor.cs
```

---

## API Endpoints

### Setup endpoints — `/api/admin/setup/` (NO authentication required)
> Reason: Must be accessible before any admin account exists.
> Guard: only operational when `SetupState.IsComplete == false`.

| Method | Route | Description |
|--------|-------|-------------|
| `GET`  | `/api/admin/setup/status` | Returns `SetupStatusDto` (isComplete, currentStep) |
| `POST` | `/api/admin/setup/validate-step-1` | Validates email uniqueness + password strength |
| `POST` | `/api/admin/setup/validate-step-3` | Tests DB path writability |
| `POST` | `/api/admin/setup/complete` | Commits all 4 steps, creates admin user, saves state |

Once `IsComplete = true`:
- All `/api/admin/setup/` POST endpoints return `403 Forbidden`
- `GET /status` still returns status (used by UI to skip past wizard)

### Auth endpoints — `/api/admin/auth/` (setup must be complete)

| Method | Route | Auth required | Description |
|--------|-------|--------------|-------------|
| `POST` | `/api/admin/auth/login` | No | Email + password → issues JWT + refresh token cookies |
| `POST` | `/api/admin/auth/logout` | Yes (cookie) | Revokes refresh token, clears cookies |
| `GET`  | `/api/admin/auth/me` | Yes (cookie) | Returns `AdminUserMeDto` (id, email, role) |
| `POST` | `/api/admin/auth/refresh` | No (refresh cookie) | Issues new JWT if refresh token valid |

### Rate limiting on login
```
Policy "admin-login": 5 attempts per 10-minute sliding window per IP
→ 429 Too Many Requests with Retry-After header
Account lockout: 5 consecutive failures → lock for 15 minutes
```

---

## Wizard UX Flow

```
Browser first visit
        │
        ▼
SetupGuardMiddleware
        │
        ├── GET /api/admin/setup/status → IsComplete=false
        │       ↓
        │   Redirect → /setup/step-1
        │
        └── IsComplete=true, no valid JWT cookie
                ↓
            Redirect → /login

━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
STEP 1 — Create Admin Account          /setup/step-1
━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
┌─────────────────────────────────────────┐
│  🚀 Welcome to Beep Streaming Admin     │
│  Let's get you set up.                  │
│                                         │
│  Display Name  [                      ] │
│  Email         [                      ] │
│  Password      [••••••••••••••••      ] │
│  Confirm       [••••••••••••••••      ] │
│  ┌─ Password requirements ────────────┐ │
│  │ ✓ 10+ characters                  │ │
│  │ ✓ Uppercase letter                │ │
│  │ ✓ Lowercase letter                │ │
│  │ ✓ Number                          │ │
│  │ ✓ Special character               │ │
│  └────────────────────────────────── ┘ │
│                          [Next →]       │
└─────────────────────────────────────────┘

━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
STEP 2 — Authentication Mode          /setup/step-2
━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
┌─────────────────────────────────────────┐
│  How should admins sign in?             │
│                                         │
│  ● Local accounts (recommended)         │
│    Manage users inside Beep Admin UI.   │
│    JWT tokens, HttpOnly cookies.        │
│                                         │
│  ○ OIDC / OpenID Connect                │
│    Delegate to Keycloak, Entra, Okta.   │
│    [Authority URL ____________]         │
│    [Client ID     ____________]         │
│                                         │
│  ○ API keys only (dev / testing)        │
│    No browser login required.           │
│                                         │
│           [← Back]      [Next →]        │
└─────────────────────────────────────────┘

━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
STEP 3 — Storage                      /setup/step-3
━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
┌─────────────────────────────────────────┐
│  Where should admin data be stored?     │
│                                         │
│  ● SQLite (recommended)                 │
│    Single file, no server required.     │
│    Path: [./beep-admin/admin.db    ]    │
│    Resolved: /app/beep-admin/admin.db   │
│    [Test write access] ✓ Writable       │
│                                         │
│  ○ JSON files                           │
│    Simple, human-readable.              │
│    Folder: [./beep-admin/          ]    │
│                                         │
│           [← Back]      [Next →]        │
└─────────────────────────────────────────┘

━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
STEP 4 — Review & Complete            /setup/step-4
━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
┌─────────────────────────────────────────┐
│  Review your configuration              │
│                                         │
│  Admin Account                          │
│  ✓ admin@example.com (Admin role)       │
│                                         │
│  Authentication                         │
│  ✓ Local accounts + JWT cookies         │
│                                         │
│  Storage                                │
│  ✓ SQLite → ./beep-admin/admin.db       │
│                                         │
│  [← Back]   [Complete Setup →]          │
│                                         │
│  → After completing, you will be        │
│    automatically logged in.             │
└─────────────────────────────────────────┘
```

---

## Security Design Details

### Password policy (validated client + server side)
- Minimum 10 characters
- At least 1 uppercase letter (`[A-Z]`)
- At least 1 lowercase letter (`[a-z]`)
- At least 1 digit (`[0-9]`)
- At least 1 special character (`[^A-Za-z0-9]`)
- Maximum 128 characters (prevent DoS via bcrypt long-password attacks)
- Reject passwords on a known dictionary list (top-100 common passwords)

### Password hashing
```csharp
// Uses ASP.NET Core built-in — no extra NuGet
// IPasswordHasher<AdminUser> already registered by AddIdentityCore<> if wired,
// OR instantiated directly. Uses:
//   Format version 3 (default in .NET 8+)
//   PBKDF2  HMAC-SHA512  210,000 iterations
//   128-bit random salt, 256-bit derived key
var hasher = new PasswordHasher<AdminUser>();
var hash   = hasher.HashPassword(user, plainTextPassword);
var result = hasher.VerifyHashedPassword(user, storedHash, plainTextPassword);
// result == PasswordVerificationResult.Success | SuccessRehashNeeded | Failed
```

### JWT cookie security
```csharp
// Cookie policy in Program.cs
options.Cookie.HttpOnly   = true;          // no JS access
options.Cookie.Secure     = true;          // HTTPS only
options.Cookie.SameSite   = SameSiteMode.Strict; // CSRF mitigation
options.Cookie.MaxAge     = TimeSpan.FromHours(1);
options.Cookie.Name       = "beep_admin_jwt";

// Refresh token cookie
refreshOptions.Cookie.Name    = "beep_admin_refresh";
refreshOptions.Cookie.MaxAge  = TimeSpan.FromDays(7);
refreshOptions.Cookie.Path    = "/api/admin/auth/refresh"; // scoped to refresh endpoint
```

### Anti-forgery
- Blazor Server already includes anti-forgery infrastructure
- Setup wizard forms use `AntiforgeryToken` (automatic with Blazor enhanced nav)
- Login form: anti-forgery token validated server-side via `IAntiforgery`

### Account lockout
```
5 consecutive failed logins:
  → Set locked_until = UtcNow + 15 minutes in DB
  → Return generic 401 "Invalid email or password" (never reveal which was wrong)
  → Log to audit_log with action="login.failed" and ip_address
After lockout period expires:
  → Reset failed_login_attempts = 0 on next successful login
Manual unlock:
  → Admin UI → Users page → "Unlock account" button
```

### Secrets in app settings
```json
// appsettings.json — checked into source control
{
  "AdminPersistence": {
    "Provider": "sqlite",
    "SqlitePath": "./beep-admin/admin.db",
    "JsonPath": "./beep-admin/"
  }
}

// appsettings.Production.json — NOT checked in / injected via env variables
{
  "AdminAuth": {
    "JwtSecret": "",         // min 32-char secret — generated on first run if empty
    "JwtIssuer": "beep-admin",
    "JwtAudience": "beep-admin-ui"
  }
}
```
> **JWT secret auto-generation**: on first run, if `AdminAuth:JwtSecret` is empty,
> `AdminSetupService.CompleteSetupAsync()` generates a cryptographically random
> 64-byte key via `RandomNumberGenerator.GetBytes(64)`, base64-encodes it,
> and persists it in the `admin_setup_state` table (SQLite) or `setup.json`.
> It is never written to `appsettings.json` automatically.

---

## TODO Checklist

### 24-A — Data models & interfaces

**Folder**: `ApiService/Administration/Models/`

- [ ] `AdminUser.cs` — record with all fields listed above
- [ ] `AdminSetupState.cs` — setup state record
- [ ] `AdminRefreshToken.cs` — refresh token record
- [ ] `Roles.cs` — static class with role constants
- [ ] `AuthModes.cs` — static class with auth mode constants

**Folder**: `ApiService/Administration/Db/`

- [ ] `IAdminDbContext.cs`
  - `Task EnsureCreatedAsync(CancellationToken ct)` — run DDL if tables don't exist
  - `Task<AdminSetupState> GetSetupStateAsync(CancellationToken ct)`
  - `Task SaveSetupStateAsync(AdminSetupState state, CancellationToken ct)`
  - `Task<AdminUser?> GetUserByEmailAsync(string email, CancellationToken ct)`
  - `Task<AdminUser?> GetUserByIdAsync(string id, CancellationToken ct)`
  - `Task<IReadOnlyList<AdminUser>> ListUsersAsync(CancellationToken ct)`
  - `Task UpsertUserAsync(AdminUser user, CancellationToken ct)`
  - `Task<AdminRefreshToken?> GetRefreshTokenByHashAsync(string hash, CancellationToken ct)`
  - `Task SaveRefreshTokenAsync(AdminRefreshToken token, CancellationToken ct)`
  - `Task RevokeUserRefreshTokensAsync(string userId, CancellationToken ct)`
  - `Task PurgeExpiredRefreshTokensAsync(CancellationToken ct)`

- [ ] `SqliteAdminDbContext.cs`
  - Constructor accepts `IOptions<AdminPersistenceOptions>`, `ILogger<SqliteAdminDbContext>`
  - Uses `Microsoft.Data.Sqlite` (already in .NET SDK, no extra package)
  - `EnsureCreatedAsync` runs the 5-table DDL in a transaction
  - All queries: parameterised `SqliteCommand` — no string interpolation in SQL
  - `UpsertUserAsync`: INSERT OR REPLACE
  - Connection string: `Data Source={resolvedPath};Mode=ReadWriteCreate`

- [ ] `JsonAdminDbContext.cs`
  - Reads/writes `setup.json`, `users.json`, `refresh_tokens.json`
  - Encrypts `users.json` and `refresh_tokens.json` with `AesGcmEncryptionProvider`
    (already exists in core security) using a key derived from machine entropy
  - Uses `System.Text.Json` with `JsonSerializerOptions.WriteIndented = true`
  - File locking: `SemaphoreSlim(1,1)` per file to prevent concurrent writes

### 24-B — Admin stores (persistent replacements)

**Folder**: `ApiService/Administration/Stores/`

- [ ] `PersistentUserStore.cs` : `IUserStore`
  - Wraps `IAdminDbContext`
  - `GetUserAsync(id)`, `FindByEmailAsync(email)`, `CreateUserAsync(user)`,
    `UpdateUserAsync(user)`, `DeleteUserAsync(id)`, `ListUsersAsync()`

- [ ] `PersistentApiKeyStore.cs` : `IApiKeyStore`
  - Stores `api_keys` table via `IAdminDbContext`
  - Key storage: only 8-char prefix (`key_prefix`) shown in UI; full key hashed with
    SHA-256 stored in `key_hash`; raw key returned **once** at creation and never stored

- [ ] `PersistentAuditLogStore.cs` : `IAuditLogStore`
  - Stores in `audit_log` table
  - `AppendAsync`, `QueryAsync` (with filter + pagination)
  - Automatic pruning: configurable retention (default 90 days), triggered on startup
    and nightly via `IHostedService` `AuditLogPruningService`

- [ ] `PersistentAuthConfigStore.cs` : `IAuthConfigStore`
  - Stores in `admin_setup_state` table (auth_mode, oidc settings via extra JSON col)
  - Sensitive values (OIDC client secret) encrypted with `AesGcmEncryptionProvider`

- [ ] `AdminSetupStore.cs` : `IAdminSetupStore`
  - New interface (not from core):
    ```csharp
    public interface IAdminSetupStore
    {
        Task<AdminSetupState> GetStateAsync(CancellationToken ct);
        Task SaveStateAsync(AdminSetupState state, CancellationToken ct);
    }
    ```
  - Delegates to `IAdminDbContext.GetSetupStateAsync` / `SaveSetupStateAsync`

### 24-C — Setup & login services

**Folder**: `ApiService/Administration/Services/`

- [ ] `IAdminSetupService.cs`
  ```csharp
  public interface IAdminSetupService
  {
      Task<SetupStatusDto>   GetStatusAsync(CancellationToken ct);
      Task<ValidationResult> ValidateStep1Async(CreateAdminRequestDto dto, CancellationToken ct);
      Task<ValidationResult> ValidateStep3Async(StorageSetupDto dto, CancellationToken ct);
      Task<AdminUser>        CompleteSetupAsync(CompleteSetupRequestDto dto, CancellationToken ct);
  }
  ```

- [ ] `AdminSetupService.cs`
  - `GetStatusAsync`: reads `IAdminSetupStore`, returns whether each step is filled
  - `ValidateStep1Async`: checks email uniqueness, runs password policy regex
  - `ValidateStep3Async`: tries `File.WriteAllBytesAsync` to a temp file at the specified path
  - `CompleteSetupAsync`:
    1. Hashes password via `AdminPasswordHasher`
    2. Creates `AdminUser` with role `Roles.Admin`
    3. Saves to `IAdminDbContext`
    4. Auto-generates JWT secret if not in config, stores it
    5. Marks `SetupState.IsComplete = true`, saves
    6. Returns created user (no password hash in return value)

- [ ] `IAdminLoginService.cs`
  ```csharp
  public interface IAdminLoginService
  {
      Task<LoginResult> LoginAsync(string email, string password, string ipAddress, CancellationToken ct);
      Task<LoginResult> RefreshAsync(string refreshToken, CancellationToken ct);
      Task             LogoutAsync(string refreshToken, CancellationToken ct);
      Task<AdminUser?> GetCurrentUserAsync(string userId, CancellationToken ct);
  }

  public sealed record LoginResult(
      bool Success, string? AccessToken, string? RefreshToken,
      DateTime? AccessTokenExpiry, string? Error, bool IsLockedOut);
  ```

- [ ] `AdminLoginService.cs`
  - `LoginAsync`:
    1. Lookup user by email (constant-time — always run hash verify even if not found)
    2. Check `locked_until` — return `IsLockedOut=true` immediately
    3. Verify password hash via `IPasswordHasher<AdminUser>.VerifyHashedPassword`
    4. On failure: increment `failed_login_attempts`, lock if ≥ 5, write audit log, return failure
    5. On success: reset `failed_login_attempts = 0`, update `last_login_at`
    6. Generate JWT (HS256, 1h, claims: sub, email, role, jti)
    7. Generate opaque refresh token (32 random bytes → base64url)
    8. Hash refresh token (SHA-256), store in DB
    9. Append audit log `action="login.success"`
    10. Return both tokens
  - `RefreshAsync`:
    1. Hash incoming refresh token, lookup in DB
    2. Check: not expired, not revoked, user still active
    3. Revoke old refresh token
    4. Issue new access JWT + new refresh token
  - `LogoutAsync`: hash incoming token, mark revoked in DB, audit log

- [ ] `AdminPasswordHasher.cs`
  ```csharp
  // Thin wrapper — allows mock injection in tests
  public sealed class AdminPasswordHasher
  {
      private readonly IPasswordHasher<AdminUser> _hasher;
      public string Hash(AdminUser user, string plainText) => _hasher.HashPassword(user, plainText);
      public bool   Verify(AdminUser user, string hash, string plainText) =>
          _hasher.VerifyHashedPassword(user, hash, plainText) != PasswordVerificationResult.Failed;
  }
  ```

### 24-D — API endpoints

**File**: `ApiService/Endpoints/SetupEndpoints.cs`

```csharp
// Group: /api/admin/setup
// All routes: RequireSetupIncomplete() custom endpoint filter
// All routes: no [Authorize] — accessible before any user exists

app.MapGroup("/api/admin/setup")
   .AddEndpointFilter<SetupNotCompleteFilter>()
   .MapGet("status",         SetupHandlers.GetStatus)
   .MapPost("validate/step-1", SetupHandlers.ValidateStep1)
   .MapPost("validate/step-3", SetupHandlers.ValidateStep3)
   .MapPost("complete",        SetupHandlers.Complete);
```

- [ ] `SetupEndpoints.cs` — maps all 4 routes, injects `IAdminSetupService`
- [ ] `SetupNotCompleteFilter.cs` — `IEndpointFilter` that returns 403 when
      `SetupState.IsComplete == true` (prevents re-running setup)
- [ ] `SetupHandlers.cs` — static handler methods (thin, call service)

**File**: `ApiService/Endpoints/AdminAuthEndpoints.cs`

```csharp
// Group: /api/admin/auth
// login + refresh: no auth required
// logout + me: require valid JWT cookie

app.MapGroup("/api/admin/auth")
   .MapPost("login",   AuthHandlers.Login)    // → sets cookies
   .MapPost("logout",  AuthHandlers.Logout)   // requires auth
   .MapGet("me",       AuthHandlers.Me)       // requires auth
   .MapPost("refresh", AuthHandlers.Refresh); // uses refresh cookie
```

- [ ] `AdminAuthEndpoints.cs` — maps 4 routes
- [ ] `AdminAuthHandlers.cs` — static handlers, thin wrappers over `IAdminLoginService`
- [ ] Cookie issue helper: `HttpContext.Response.Cookies.Append(...)` with full security options

### 24-E — Setup guard (API service)

**File**: `ApiService/Authorization/SetupGuardFilter.cs`

- [ ] `SetupGuardFilter.cs` — `IEndpointFilter` used on admin dashboard endpoints
  - If `SetupState.IsComplete == false` → 503 with `{"error":"setup_required","setupUrl":"/setup/step-1"}`
  - Cached result (30s) to avoid hitting DB on every request

### 24-F — Contracts (Web.Contracts)

**Folder**: `Web.Contracts/Admin/`

- [ ] `SetupDtos.cs`
  ```csharp
  public record SetupStatusDto(bool IsComplete, string AuthMode, string DbProvider);
  public record CreateAdminRequestDto(string Email, string DisplayName, string Password, string ConfirmPassword);
  public record AuthModeSetupDto(string Mode, string? OidcAuthority, string? OidcClientId);
  public record StorageSetupDto(string Provider, string Path);
  public record CompleteSetupRequestDto(
      CreateAdminRequestDto AdminAccount,
      AuthModeSetupDto      Authentication,
      StorageSetupDto       Storage);
  public record ValidationResult(bool IsValid, IReadOnlyList<string> Errors);
  ```

- [ ] `LoginDtos.cs`
  ```csharp
  public record LoginRequestDto(string Email, string Password);
  public record LoginResponseDto(bool Success, string? Error, bool IsLockedOut,
      string? DisplayName, string? Role, DateTime? AccessTokenExpiry);
  // No token in body — tokens are in HttpOnly cookies
  public record AdminMeDto(string Id, string Email, string DisplayName, string Role, DateTime? LastLoginAt);
  ```

- [ ] `IAdminSetupClient.cs`
  ```csharp
  public interface IAdminSetupClient
  {
      Task<SetupStatusDto>   GetStatusAsync(CancellationToken ct = default);
      Task<ValidationResult> ValidateStep1Async(CreateAdminRequestDto dto, CancellationToken ct = default);
      Task<ValidationResult> ValidateStep3Async(StorageSetupDto dto, CancellationToken ct = default);
      Task<SetupStatusDto>   CompleteSetupAsync(CompleteSetupRequestDto dto, CancellationToken ct = default);
  }
  ```

- [ ] `IAdminAuthClient.cs`
  ```csharp
  public interface IAdminAuthClient
  {
      Task<LoginResponseDto>  LoginAsync(LoginRequestDto dto, CancellationToken ct = default);
      Task                    LogoutAsync(CancellationToken ct = default);
      Task<AdminMeDto?>       GetMeAsync(CancellationToken ct = default);
      Task<LoginResponseDto>  RefreshAsync(CancellationToken ct = default);
  }
  ```

- [ ] `AdminSetupHttpClient.cs` — typed HTTP client implementing `IAdminSetupClient`
- [ ] `AdminAuthHttpClient.cs` — typed HTTP client implementing `IAdminAuthClient`
  - Must forward cookies: `HttpClientHandler.UseCookies = true` (handled by Blazor Server's shared `HttpContext`)

### 24-G — Web middleware & auth service

**File**: `Web.Web/Infrastructure/Auth/SetupGuardMiddleware.cs`

- [ ] `SetupGuardMiddleware.cs`
  - Excluded paths: `/setup/*`, `/login`, `/logout`, `/_blazor/*`, `/_framework/*`, `/favicon.ico`
  - Logic:
    ```
    1. GET /api/admin/setup/status
       → IsComplete=false  → NavigationManager.NavigateTo("/setup/step-1", forceLoad:true)
       → IsComplete=true  → continue
    2. Read "beep_admin_jwt" cookie
       → valid JWT → set ClaimsPrincipal, continue
       → missing/invalid → NavigationManager.NavigateTo("/login", forceLoad:true)
    ```
  - Implemented as Blazor `ICircuitHandler` or scoped service called from `App.razor`
    (not ASP.NET middleware — Blazor Server uses circuit lifecycle)

- [ ] `IAdminAuthService.cs`
  ```csharp
  public interface IAdminAuthService
  {
      bool      IsAuthenticated { get; }
      string?   CurrentUserId  { get; }
      string?   CurrentEmail   { get; }
      string?   CurrentRole    { get; }
      bool      IsAdmin        { get; }
      Task<LoginResponseDto> LoginAsync(string email, string password, CancellationToken ct);
      Task      LogoutAsync(CancellationToken ct);
      Task      RefreshIfNeededAsync(CancellationToken ct);
  }
  ```

- [ ] `AdminAuthService.cs`
  - Scoped service (one per Blazor circuit)
  - Calls `IAdminAuthClient` (typed HTTP client)
  - Uses `AuthenticationStateProvider` to propagate claims to Blazor
  - `RefreshIfNeededAsync`: called in `OnInitializedAsync` of layout — refreshes JWT
    when `AccessTokenExpiry < UtcNow + 5min`

**File**: `Web.Web/Infrastructure/Auth/BeepAdminAuthStateProvider.cs`

- [ ] `BeepAdminAuthStateProvider.cs` : `AuthenticationStateProvider`
  - Returns `AuthenticationState` based on `IAdminAuthService` current claims
  - Calls `NotifyAuthenticationStateChanged` after login/logout

### 24-H — Web layout (Setup wizard)

**File**: `Web.Web/Components/Layout/SetupLayout.razor`

- [ ] `SetupLayout.razor`
  - No `AdminLayout`, no nav drawer
  - Full-screen centered card layout
  - Progress stepper at top (MudStepper or custom 4-dot indicator)
  - `@layout SetupLayout` used by all `/setup/*` pages

### 24-I — Wizard pages

**Page: `/setup` → `SetupGuard.razor`**
- [ ] `SetupGuard.razor`
  - `@page "/setup"`
  - Calls `IAdminSetupClient.GetStatusAsync()`
  - If complete → navigate to `/`
  - If not complete → navigate to `/setup/step-1`

**Page: `/setup/step-1` → `WizardStep1.razor` + `.cs`**
- [ ] Displays Create Admin Account form
- [ ] Client-side password strength indicator (real-time MudProgressLinear based on policy checks)
- [ ] On "Next": `ValidateStep1Async` via `IAdminSetupClient`
  - Errors shown inline under fields
  - Success → stores step data in wizard state service, navigates to step-2

**Page: `/setup/step-2` → `WizardStep2.razor` + `.cs`**
- [ ] Three auth mode cards (Local, OIDC, API keys) — styled as selectable tiles
- [ ] Selecting OIDC reveals Authority URL + Client ID text fields
- [ ] No server validation needed (validated on complete)
- [ ] Back → step-1, Next → step-3

**Page: `/setup/step-3` → `WizardStep3.razor` + `.cs`**
- [ ] Two provider option cards (SQLite, JSON)
- [ ] Path input with resolved absolute path shown below
- [ ] "Test write access" button → `ValidateStep3Async` → inline result chip
- [ ] Back → step-2, Next → step-4

**Page: `/setup/step-4` → `WizardStep4.razor` + `.cs`**
- [ ] Read-only summary of all 3 steps
- [ ] "Complete Setup" button → `CompleteSetupAsync` via `IAdminSetupClient`
  - On success → `LoginAsync` automatically (auto-login as the created admin)
  - Navigate to `/` with success snackbar
  - On error → show error banner, allow going back

**Wizard state service**: `WizardStateService.cs` (scoped)
- [ ] Holds all 3 steps' data across page navigations
- [ ] Reset on successful completion

### 24-J — Login & logout pages

**Page: `/login` → `LoginPage.razor` + `.cs`**
- [ ] `@layout SetupLayout` (same minimal layout)
- [ ] Email + Password fields
- [ ] Submit → `IAdminAuthService.LoginAsync()`
- [ ] On locked-out response → show "Account temporarily locked. Try again in X minutes."
- [ ] On success → navigate to the return URL (from query string) or `/`
- [ ] "Forgot password?" link → placeholder page (v2 feature)

**Page: `/logout` → `LogoutPage.razor`**
- [ ] `@page "/logout"`
- [ ] `OnInitializedAsync`: calls `IAdminAuthService.LogoutAsync()`, redirect to `/login`

### 24-K — AdminLayout integration

**File**: `Web.Web/Components/Layout/AdminLayout.razor.cs`

- [ ] Inject `IAdminAuthService`
- [ ] Display `_currentUserEmail` (from `AdminAuthService.CurrentEmail`) in AppBar user menu
- [ ] Add user menu chip: Avatar initials (first letter of email) → dropdown with "Sign out"
- [ ] "Sign out" → `NavigationManager.NavigateTo("/logout")`

### 24-L — ApiService `Program.cs` updates

Replace InMemory store registrations in `ApiService/Program.cs`:

```csharp
// REMOVE:
builder.Services.AddSingleton<IAuditLogStore, InMemoryAuditLogStore>();
builder.Services.AddSingleton<IApiKeyStore, InMemoryApiKeyStore>();
builder.Services.AddSingleton<IUserStore, InMemoryUserStore>();
builder.Services.AddSingleton<IAuthConfigStore, InMemoryAuthConfigStore>();

// ADD:
builder.Services.Configure<AdminPersistenceOptions>(
    builder.Configuration.GetSection("AdminPersistence"));
builder.Services.AddSingleton<IAdminDbContext, SqliteAdminDbContext>();
// (or JsonAdminDbContext if Provider == "json" — decided at startup)
builder.Services.AddSingleton<IAdminSetupStore, AdminSetupStore>();
builder.Services.AddSingleton<IUserStore, PersistentUserStore>();
builder.Services.AddSingleton<IApiKeyStore, PersistentApiKeyStore>();
builder.Services.AddSingleton<IAuditLogStore, PersistentAuditLogStore>();
builder.Services.AddSingleton<IAuthConfigStore, PersistentAuthConfigStore>();
builder.Services.AddSingleton<IAdminSetupService, AdminSetupService>();
builder.Services.AddSingleton<IAdminLoginService, AdminLoginService>();
builder.Services.AddSingleton<AdminPasswordHasher>();
builder.Services.AddSingleton<IPasswordHasher<AdminUser>, PasswordHasher<AdminUser>>();

// Rate limiting for login endpoint
builder.Services.AddRateLimiter(o => o.AddSlidingWindowLimiter("admin-login", opts =>
{
    opts.Window              = TimeSpan.FromMinutes(10);
    opts.SegmentsPerWindow   = 5;
    opts.PermitLimit         = 5;
    opts.QueueLimit          = 0;
    opts.QueueProcessingOrder = QueueProcessingOrder.NewestFirst;
}));

// Run DB bootstrap at startup
var app = builder.Build();
await app.Services.GetRequiredService<IAdminDbContext>().EnsureCreatedAsync(CancellationToken.None);
```

- [ ] Add NuGet: `Microsoft.Data.Sqlite` (already in .NET SDK — likely no-add needed, verify)
- [ ] Add NuGet: `Microsoft.AspNetCore.Identity.Core` (for `IPasswordHasher<T>`)
  - Actually: `PasswordHasher<T>` is in `Microsoft.Extensions.Identity.Core` — check if already transitive

### 24-M — Web.Web `Program.cs` & AppHost updates

**Web.Web `Program.cs`**:
- [ ] Register `IAdminSetupClient` as typed HTTP client pointing to ApiService
- [ ] Register `IAdminAuthClient` as typed HTTP client pointing to ApiService (with cookie forwarding)
- [ ] Register `IAdminAuthService` as scoped
- [ ] Register `BeepAdminAuthStateProvider` → replace the default provider:
  ```csharp
  builder.Services.AddScoped<AuthenticationStateProvider, BeepAdminAuthStateProvider>();
  builder.Services.AddAuthorizationCore();
  ```
- [ ] Add Blazor cookie forwarding so HTTP clients include the JWT cookie from the browser circuit

**AppHost** (optional — for persistent SQLite in Docker):
- [ ] Add volume mount for `beep-admin.db` path in AppHost container configuration
  ```csharp
  apiService.WithVolume("beep-admin-data", "/app/beep-admin");
  ```

### 24-N — `appsettings.json` updates

**`ApiService/appsettings.json`**:
- [ ] Add section:
  ```json
  "AdminPersistence": {
    "Provider": "sqlite",
    "SqlitePath": "./beep-admin/admin.db",
    "JsonPath":   "./beep-admin/"
  }
  ```

**`ApiService/appsettings.Development.json`**:
- [ ] Add section:
  ```json
  "AdminPersistence": {
    "Provider": "sqlite",
    "SqlitePath": "./beep-admin/dev-admin.db"
  },
  "AdminAuth": {
    "JwtSecret":   "",
    "JwtIssuer":   "beep-admin-dev",
    "JwtAudience": "beep-admin-ui-dev",
    "JwtExpiryMinutes": 60,
    "RefreshTokenExpiryDays": 7
  }
  ```

### 24-O — Audit log pruning service

**File**: `ApiService/Administration/Services/AuditLogPruningService.cs` : `BackgroundService`

- [ ] Runs once at startup then every 24 hours
- [ ] Deletes audit log rows older than `N days` (default 90, configurable)
- [ ] Logs how many rows were pruned

---

## Testing Notes

> Unit tests should cover security-critical paths:

- [ ] `AdminPasswordHasher`: verify hash → success, verify wrong password → fail, verify tampered hash → fail
- [ ] `AdminLoginService`: 5 failed attempts → lockout, lockout expiry → unlock, success → tokens issued
- [ ] `AdminSetupService.ValidateStep1Async`: password policy edge cases (8 chars → fail, 10 chars valid → pass)
- [ ] `SqliteAdminDbContext`: in-memory SQLite for tests (`Data Source=:memory:`)
- [ ] `SetupNotCompleteFilter`: returns 403 when setup is complete, 200 when not

---

## Dependencies & NuGet

| Package | Version | Where | Notes |
|---------|---------|-------|-------|
| `Microsoft.Data.Sqlite` | 9.x | ApiService | Usually already transitive from EF packages; verify |
| `Microsoft.Extensions.Identity.Core` | 10.x | ApiService | Provides `IPasswordHasher<T>` — may already be transitive |
| `System.IdentityModel.Tokens.Jwt` | 8.x | ApiService | Already added in Phase 13 auth wiring — verify |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 10.x | ApiService | Already added Phase 13 — verify |
| `Microsoft.AspNetCore.RateLimiting` | built-in | ApiService | Ships with ASP.NET Core 7+ — no package needed |

> **Goal**: zero new packages if possible. Check all are already transitive before adding.

---

## Implementation Order

1. **Models + IAdminDbContext** (24-A) — defines the contract
2. **SqliteAdminDbContext** (24-A) — persistence layer
3. **Persistent stores** (24-B) — replaces InMemory
4. **AdminPasswordHasher + AdminSetupService** (24-C) — core logic
5. **AdminLoginService** (24-C) — auth logic
6. **SetupEndpoints + AdminAuthEndpoints** (24-D, 24-E) — API surface
7. **ApiService Program.cs** (24-L) — wire it all up, swap InMemory
8. **Contracts DTOs + clients** (24-F) — typed HTTP client interfaces
9. **SetupGuard middleware + AdminAuthService** (24-G) — Web.Web guard
10. **SetupLayout** (24-H)
11. **Wizard pages step 1–4** (24-I)
12. **Login / Logout pages** (24-J)
13. **AdminLayout user menu** (24-K)
14. **Web.Web Program.cs** (24-M)
15. **AuditLogPruningService** (24-O)
16. **appsettings updates** (24-N)

---

## What Does NOT Change

- All existing Fluxor slices — no changes
- All existing streaming admin pages — no changes
- All existing `IStreamingAdminService` methods — no changes
- SignalR hub and broadcasters — no changes
- Demo data service — no changes
- Existing Phase 13 Security pages — they now read persistent data instead of InMemory

The only behavioral change visible to users who already had InMemory data:
data is gone on restart → but that was always the case. Now it persists.

---

## Estimated File Count

| Area | New files | Modified files |
|------|-----------|----------------|
| ApiService/Administration | 18 | 0 |
| ApiService/Endpoints | 4 | 0 |
| ApiService/Authorization | 2 | 1 (existing filter) |
| ApiService Program.cs | 0 | 1 |
| ApiService appsettings | 0 | 2 |
| Web.Contracts/Admin | 6 | 0 |
| Web.Web/Infrastructure/Auth | 3 | 0 |
| Web.Web/Layout | 2 | 1 (AdminLayout) |
| Web.Web/Setup pages | 10 | 0 |
| Web.Web/Auth pages | 3 | 0 |
| Web.Web Program.cs | 0 | 1 |
| **Total** | **48** | **6** |
