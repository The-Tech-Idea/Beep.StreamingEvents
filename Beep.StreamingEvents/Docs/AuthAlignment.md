# Auth Alignment — Stream vs Admin HTTP

`Beep.StreamingEvents` has two distinct authentication paths that share the same
configuration primitive (`OidcConfig`) but operate at different layers.

---

## Layering diagram

```
┌────────────────────────────────────────────────────────────────────┐
│  Admin HTTP API  (Beep.StreamingEvents.Web.ApiService)             │
│  ASP.NET Core middleware pipeline                                  │
│  AuthServiceExtensions.AddBeepAuthentication()                     │
│  Mode: None | JWT | OIDC | ApiKey  ← appsettings "Auth:Mode"       │
│  OIDC branch → AddJwtBearer / AddOpenIdConnect (standard MS stack) │
│  API Key branch → ApiKeyAuthenticationHandler                      │
│  AuthConfigDto.Oidc embeds OidcConfig (shared primitive)           │
└──────────────────────────────┬─────────────────────────────────────┘
                               │  same OidcConfig instance
┌──────────────────────────────▼─────────────────────────────────────┐
│  Stream interceptor pipeline  (Beep.StreamingEvents core)          │
│  StreamAuthMiddleware  (IProducerInterceptor + IConsumerInterceptor)│
│  ITokenValidator → OidcTokenValidator(OidcConfig)                  │
│  Validates tokens on every publish / consume event                 │
│  Sets StreamIdentity on interceptor context metadata               │
└────────────────────────────────────────────────────────────────────┘
```

---

## Why two separate paths?

| Dimension | Admin HTTP auth | Stream interceptor auth |
|-----------|-----------------|------------------------|
| Transport | HTTP/S request | Stream event headers |
| Framework | ASP.NET Core middleware | Custom interceptor pipeline |
| Token location | `Authorization: Bearer {token}` HTTP header | `x-security-token` stream header |
| Identity type | `ClaimsPrincipal` | `StreamIdentity` |
| Config binding | `IConfiguration "Auth:*"` (appsettings) | `OidcConfig` (direct DI) |
| Revocation | Framework-managed | `OidcTokenValidator.CheckRevocationAsync` |

The two paths must remain separate because they serve different transports with different
identity contracts. Merging them into a single middleware would introduce a transport
dependency between the core streaming library and ASP.NET Core.

---

## Shared primitive: `OidcConfig`

`OidcConfig` (defined in `Security/ITokenValidator.cs`) is the **single shared primitive**
that both paths consume:

- **Stream path:** `OidcTokenValidator(OidcConfig)` is registered in DI and injected into
  `StreamAuthMiddleware`.
- **Admin HTTP path:** `AuthConfigDto.Oidc` embeds `OidcConfig?`. When `Mode = "OIDC"`,
  `AuthServiceExtensions` reads this instance and configures `AddJwtBearer` / `AddOpenIdConnect`.

A single `OidcConfig` instance may be created from configuration and injected into both.

---

## Mode string constants

Two constant classes exist for mode strings:

| Class | Location | Values |
|-------|----------|--------|
| `AuthMode` | `Admin.Security.SecurityDtos` (stream layer) | `"Disabled"`, `"JWT"`, `"ApiKey"`, `"OAuth2"`, `"OIDC"` |
| `AdminAuthModes` | `Web.ApiService.Administration.Models` (web layer) | `"local"`, `"oidc"`, `"apikey"` |

All runtime comparisons use `StringComparison.OrdinalIgnoreCase`, so case differences are
safe. **However**, keep new constants aligned in both classes to prevent confusion.

---

## Configuration example

```json
{
  "Auth": {
    "Mode": "OIDC",
    "Oidc": {
      "Authority": "https://login.microsoftonline.com/{tenant}/v2.0",
      "ClientId": "your-client-id",
      "Audience": "api://your-audience",
      "ValidateIssuer": true,
      "ValidateAudience": true,
      "EnableRevocationCheck": false
    }
  }
}
```

The same JSON block is bound into `AuthConfigDto.Oidc` for admin HTTP auth **and** directly
deserialized into an `OidcConfig` instance for `OidcTokenValidator`.

---

## Wiring both paths from a single config section

```csharp
// In Program.cs / Startup.cs

var oidcConfig = builder.Configuration
    .GetSection("Auth:Oidc")
    .Get<OidcConfig>() ?? new OidcConfig();

// Stream auth
builder.Services.AddSingleton(oidcConfig);
builder.Services.AddSingleton<ITokenValidator, OidcTokenValidator>();

// Admin HTTP auth (reads the same section via AuthServiceExtensions)
builder.Services.AddBeepAuthentication(builder.Configuration);
```

---

## Not yet implemented (follow-up)

`AuthServiceExtensions` currently falls back to API-key-only for `JWT` and `OIDC` modes with
a comment placeholder. The full `AddJwtBearer` / `AddOpenIdConnect` wiring is deferred to when
`Microsoft.AspNetCore.Authentication.JwtBearer` is added as a project dependency.

---

## See also

- `Security/ITokenValidator.cs` — `OidcConfig`, `ITokenValidator`, `TokenValidationResult`
- `Security/OidcTokenValidator.cs` — stream interceptor OIDC implementation
- `Security/StreamAuthMiddleware.cs` — stream interceptor auth middleware
- `Admin/Security/SecurityDtos.cs` — `AuthConfigDto`, `AuthMode` constants
- `Web.ApiService/Infrastructure/Auth/AuthServiceExtensions.cs` — admin HTTP auth wiring
- `Web.ApiService/Administration/Models/AdminAuthModes.cs` — web-layer mode constants
