using System;
using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

// ── Auth config ───────────────────────────────────────────────────────────────

/// <summary>
/// Allowed values for <see cref="AuthConfigDto.Mode"/>.
/// Use these constants instead of raw strings to avoid mismatches.
/// </summary>
public static class AuthMode
{
    public const string Disabled = "Disabled";
    public const string Jwt      = "JWT";
    public const string ApiKey   = "ApiKey";
    public const string OAuth2   = "OAuth2";
    public const string Oidc     = "OIDC";
}

public sealed record AuthConfigDto
{
    public string  Mode              { get; set; } = AuthMode.Disabled; // Disabled | JWT | ApiKey | OAuth2 | OIDC
    public string? Authority         { get; set; }
    public string? Audience          { get; set; }
    public string? ClientId          { get; set; }
    public string? Issuer            { get; set; }
    public List<string> Scopes       { get; set; } = [];
    public int     TokenExpiryMinutes { get; set; } = 60;

    /// <summary>OIDC-specific configuration. Populated when Mode is "OIDC".</summary>
    public OidcConfig? Oidc          { get; set; }
}

// ── Users ─────────────────────────────────────────────────────────────────────

public sealed record UserAssignmentDto
{
    public string                  PrincipalId  { get; init; } = string.Empty;
    public string                  Email        { get; init; } = string.Empty;
    public IReadOnlyList<string>   Roles        { get; init; } = [];
    public IReadOnlyList<string>   TenantScope  { get; init; } = [];
    public DateTimeOffset?         LastLoginAt  { get; init; }
}

public sealed record UserAssignmentModel
{
    public string       PrincipalId { get; set; } = string.Empty;
    public string       Email       { get; set; } = string.Empty;
    public List<string> Roles       { get; set; } = [];
    public List<string> TenantScope { get; set; } = [];
}

// ── API keys ──────────────────────────────────────────────────────────────────

public sealed record ApiKeyDto
{
    public string                KeyId       { get; init; } = string.Empty;
    public string                Description { get; init; } = string.Empty;
    public string                Status      { get; init; } = "Active"; // Active | Revoked | Expired
    public IReadOnlyList<string> Scopes      { get; init; } = [];
    public string?               TenantScope { get; init; }
    public DateTimeOffset        CreatedAt   { get; init; }
    public DateTimeOffset?       ExpiresAt   { get; init; }
}

public sealed record GenerateApiKeyResultDto
{
    public string                KeyId       { get; init; } = string.Empty;
    public string                PlainKey    { get; init; } = string.Empty; // Shown once only
    public string                Description { get; init; } = string.Empty;
    public IReadOnlyList<string> Scopes      { get; init; } = [];
    public DateTimeOffset?       ExpiresAt   { get; init; }
}

public sealed record GenerateApiKeyModel
{
    public string          Description { get; set; } = string.Empty;
    public List<string>    Scopes      { get; set; } = [];
    public string?         TenantScope { get; set; }
    public DateTimeOffset? ExpiresAt   { get; set; }
}

// ── Audit log ─────────────────────────────────────────────────────────────────

public sealed record AuditLogEntryDto
{
    public string         EntryId   { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; }
    public string         Principal { get; init; } = string.Empty;
    public string         Action    { get; init; } = string.Empty;
    public string         Resource  { get; init; } = string.Empty;
    public string?        Details   { get; init; }
    public string         Result    { get; init; } = "Success"; // Success | Failure | Denied
    public string?        Tenant    { get; init; }
    public string?        IpAddress { get; init; }
}

public sealed record AuditLogFilter
{
    public string?         Principal { get; set; }
    public string?         Action    { get; set; }
    public string?         Result    { get; set; }
    public DateTimeOffset? From      { get; set; }
    public DateTimeOffset? To        { get; set; }
}

// ── API key validation ────────────────────────────────────────────────────────

/// <summary>Per-key record returned by <see cref="IApiKeyStore.ValidateAsync"/>.</summary>
public sealed record ApiKeyRecord
{
    public required string   KeyId       { get; init; }
    public required string[] Scopes      { get; init; }
    public required string   TenantScope { get; init; }
    public DateTimeOffset?   ExpiresAt   { get; init; }
}
