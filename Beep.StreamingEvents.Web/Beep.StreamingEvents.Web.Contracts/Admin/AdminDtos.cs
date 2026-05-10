namespace Beep.StreamingEvents.Web.Contracts.Admin;

// ── Setup ─────────────────────────────────────────────────────────────────────

public sealed record SetupStatusResponse(bool IsComplete);
public sealed record SetupSummaryResponse(bool IsComplete, string DbProvider, string? DbPath, string AuthMode, string AdminEmail);

public sealed record Step1Request(string DbProvider, string? DbPath);
public sealed record Step2Request(string AdminEmail, string AdminDisplayName, string AdminPassword);
public sealed record Step3Request(string AuthMode, string? JwtSecret, string? OidcAuthority, string? OidcClientId);

public sealed record SetupValidationError(string[] Errors);

// ── Auth ──────────────────────────────────────────────────────────────────────

public sealed record AdminLoginRequest(string Email, string Password);

public sealed record AdminLoginResponse(string AccessToken, int ExpiresInSeconds);
