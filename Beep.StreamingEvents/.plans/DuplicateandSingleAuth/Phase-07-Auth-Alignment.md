# Phase 07 — Stream vs Admin Auth Alignment

**Status:** Pending  
**Prerequisites:** Phase 06 complete  
**Risk:** Low-Medium — auth changes require explicit threat-model check; `RequireAuthenticated` invariant must not be weakened

---

## Objective

Map the stream pipeline authentication surface against the admin HTTP authentication surface. Decide whether a shared `OidcConfig` usage model is appropriate (Options A/B/C). Fix the raw `HttpClient` instantiation in `OidcTokenValidator` to prevent socket exhaustion in hosted scenarios.

---

## In scope

- Read `StreamingAdminSecurityService.cs` and Web startup auth registration
- Produce auth surface comparison table
- Record recommendation (Option A / B / C) with rationale
- `OidcTokenValidator` `HttpClient` injection fix (bonus — low risk)
- Threat-model note confirming `RequireAuthenticated` invariant

## Out of scope

- Changing authentication logic or token validation semantics
- Adding new auth features
- Weakening any default security posture

---

## Target files

| Path | Change type | Risk |
|------|------------|------|
| `Beep.StreamingEvents/Security/OidcTokenValidator.cs` | Code — `HttpClient` injection | L |
| `Beep.StreamingEvents.Web/…/Administration/Security/StreamingAdminSecurityService.cs` | Read + possible XML doc | L |
| `Beep.StreamingEvents/Security/ITokenValidator.cs` | XML doc (if needed) | L |

---

## Stream auth surface (confirmed from source)

### `ITokenValidator.cs`

Defines:
- `ITokenValidator` — `ValidateAsync(string token, string? topic, CancellationToken)` → `TokenValidationResult`
- `TokenValidationResult` — `IsValid`, `Identity`, `Claims`
- `OidcConfig` — `Authority`, `ClientId`, `Audience`, `RequireHttpsMetadata`, `RevocationEndpoint`
- `StreamIdentity` — `Sub`, `Name`, `Roles`, `Claims`

### `OidcTokenValidator.cs`

- Implements `ITokenValidator`, `IDisposable`
- Uses `ConfigurationManager<OpenIdConnectConfiguration>` from `Microsoft.IdentityModel`
- Caches JWKS keys (rotation handled by `ConfigurationManager`)
- Supports optional revocation via introspection endpoint (`CheckRevocationAsync`)
- **Issue:** `private readonly HttpClient _http = new();` — raw instantiation, no `IHttpClientFactory`

### `StreamAuthMiddleware.cs`

- Implements `IProducerInterceptor` (order `-100`) and `IConsumerInterceptor` (order `-100`)
- Extracts `Bearer {token}` from `StreamHeaderNames.SecurityToken` metadata header
- Sets `context.Metadata["identity"]` as `StreamIdentity`
- **`RequireAuthenticated = true` by default — must remain true**
- Rejects unauthenticated messages with `StreamInterceptionResult.Reject(...)`

---

## Admin auth surface (to investigate during implementation)

During phase execution:
1. Read `Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.ApiService/Administration/Security/StreamingAdminSecurityService.cs`
2. Read Web `Program.cs` or `Startup.cs` to find JWT bearer registration
3. Check `appsettings.json` for `Oidc` section structure
4. Compare with `OidcConfig` fields

Fill in the table below during implementation:

| Aspect | Stream auth | Admin HTTP auth |
|--------|-------------|-----------------|
| Auth mechanism | `ITokenValidator` + `OidcTokenValidator` | *(fill in)* |
| Token extraction | `StreamHeaderNames.SecurityToken` metadata | *(fill in)* |
| Config type | `OidcConfig` | *(fill in)* |
| Config source | `BeepStreamConfigFile` keys `security.oidc.*` | *(fill in)* |
| Default deny | `RequireAuthenticated = true` | *(fill in)* |
| JWKS caching | `ConfigurationManager<OpenIdConnectConfiguration>` | *(fill in)* |
| Revocation | Optional via `RevocationEndpoint` | *(fill in)* |

---

## Options (record recommendation in this doc after investigation)

### Option A — Shared `OidcConfig`

Web admin auth reads `OidcConfig` from `BeepStreamConfigFile` and instantiates `OidcTokenValidator`. Single config model, single validator implementation.

**Pros:** One config shape, one normalization path, one JWKS cache.  
**Cons:** Web package depends on core security types (likely already true); admin and stream validators share an `HttpClient` instance — consider singleton lifetime carefully.

### Option B — Independent configs, same `appsettings` section

Web admin uses ASP.NET Core `JwtBearerOptions`; stream uses `OidcConfig`. Both read from the same `appsettings.json` OIDC section (e.g. `"Oidc": { "Authority": ..., "ClientId": ... }`). A `BeepStreamHostConfiguration` binding maps those keys into `OidcConfig`.

**Pros:** Each layer uses its native auth model; minimal coupling.  
**Cons:** Two configs to keep in sync; possible drift.

### Option C — Shared builder helper

New `OidcConfigBuilder.FromConfiguration(IConfiguration section)` in core security, consumed by:
1. Stream middleware setup (builds `OidcConfig` → `OidcTokenValidator`)
2. Web JWT options setup (`options.Authority = oidcConfig.Authority` etc.)

**Pros:** Single parsing location; each layer still uses its native model.  
**Cons:** Slightly more surface area in core package.

---

## `OidcTokenValidator` `HttpClient` injection fix

Current (line ~31):
```csharp
private readonly HttpClient _http = new();
```

Proposed:
```csharp
private readonly HttpClient _http;
private readonly bool _ownsHttp;

public OidcTokenValidator(OidcConfig config, HttpClient? httpClient = null)
{
    _config = config;
    if (httpClient is not null)
    {
        _http = httpClient;
        _ownsHttp = false;
    }
    else
    {
        _http = new HttpClient();
        _ownsHttp = true;
    }
}

public void Dispose()
{
    if (_ownsHttp) _http.Dispose();
    // ... existing disposal
}
```

In DI-hosted scenarios, register `HttpClient` via `IHttpClientFactory` and inject it:
```csharp
services.AddHttpClient<OidcTokenValidator>();
```

---

## Threat model note

The following invariants must be preserved by any change in this phase:

1. `StreamAuthMiddleware.RequireAuthenticated` defaults to `true` — never change the default.
2. A message with no `SecurityToken` header is **rejected** (not forwarded) when `RequireAuthenticated = true`.
3. An expired or invalid token is **rejected** regardless of the `RequireAuthenticated` setting.
4. Admin auth and stream auth may intentionally use **different** `OidcTokenValidator` instances (different JWKS caches, different revocation endpoints) — a shared validator is not mandatory.

---

## Implementation checklist

- [ ] Read `StreamingAdminSecurityService.cs` and Web startup to understand admin auth surface
- [ ] Complete the auth surface comparison table in this doc
- [ ] Choose Option A / B / C — write recommendation section with rationale
- [ ] If Option A or C: implement shared config adapter; write one unit test confirming `OidcConfig` round-trips from `appsettings.json` section
- [ ] Fix `OidcTokenValidator` `HttpClient` injection as specified above
- [ ] Confirm `StreamAuthMiddleware.RequireAuthenticated` remains `true` after any change
- [ ] Write "Threat Model Note" as a section in this doc (fill in the table above)
- [ ] `dotnet build` full solution — zero errors
- [ ] `dotnet test Beep.StreamingEvents.Tests/...` — all green
- [ ] `dotnet build Beep.StreamingEvents.Web/...ApiService.csproj` — zero errors

---

## Intentional behavior changes

| Change | Before | After | Rationale |
|--------|--------|-------|-----------|
| `OidcTokenValidator` ctor accepts `HttpClient?` | Always creates `new HttpClient()` | Accepts injected client; creates own only if null | Prevents socket exhaustion in ASP.NET Core hosts |

---

## Verification

```bash
dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj
dotnet build Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.ApiService/Beep.StreamingEvents.Web.ApiService.csproj
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj
```

---

## Rollback

Revert `OidcTokenValidator.cs` to the `private readonly HttpClient _http = new()` form. Remove any shared config adapter added under Options A/C.

---

## Recommendation

*(to be filled in during implementation after reading admin auth code)*

**Chosen option:** _  
**Rationale:** _

---

## Follow-ups

- Consider an architecture test that asserts `StreamAuthMiddleware.RequireAuthenticated` has no `set` with `false` as default in the compiled assembly.
- Long-term: consolidate OIDC token introspection to a shared `ITokenIntrospectionService` if both stream and admin need revocation checks.
