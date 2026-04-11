using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// Validates bearer tokens (JWT / OAuth2 / OIDC).
/// </summary>
public interface ITokenValidator
{
    /// <summary>Validates the given access token and returns the result.</summary>
    Task<TokenValidationResult> ValidateAsync(string token, CancellationToken ct = default);
}

/// <summary>Result of token validation.</summary>
public sealed class TokenValidationResult
{
    public bool   IsValid  { get; set; }
    public string Subject  { get; set; } = string.Empty;
    public string Issuer   { get; set; } = string.Empty;
    public IReadOnlyList<string> Roles  { get; set; } = [];
    public IReadOnlyList<string> Scopes { get; set; } = [];
    public IDictionary<string, string> Claims { get; set; } = new Dictionary<string, string>();
    public string? Error { get; set; }
}

/// <summary>
/// Per-topic encryption settings.
/// </summary>
public sealed class TopicEncryptionConfig
{
    public bool   Enabled   { get; set; }
    public string KeyId     { get; set; } = string.Empty;
    public string Algorithm { get; set; } = "AES-256-GCM";
}

/// <summary>
/// OIDC provider configuration for token validation.
/// <para>
/// <b>Shared configuration primitive</b> — used by both the stream interceptor layer
/// (<see cref="OidcTokenValidator"/> + <see cref="StreamAuthMiddleware"/>) and the
/// admin HTTP API layer (<c>AuthConfigDto.Oidc</c> in
/// <c>TheTechIdea.Beep.StreamandEvents.Admin.Security</c>).
/// A single instance of this class may be created and injected into both paths.
/// </para>
/// <para>See <c>Docs/AuthAlignment.md</c> for the full layering diagram.</para>
/// </summary>
public sealed class OidcConfig
{
    /// <summary>OIDC authority URL, e.g. https://login.microsoftonline.com/{tenant}/v2.0</summary>
    public string Authority           { get; set; } = string.Empty;

    /// <summary>OAuth2 client ID.</summary>
    public string ClientId            { get; set; } = string.Empty;

    /// <summary>Expected audience (typically the API's client ID).</summary>
    public string Audience            { get; set; } = string.Empty;

    /// <summary>Whether to validate the token issuer.</summary>
    public bool   ValidateIssuer      { get; set; } = true;

    /// <summary>Whether to validate the token audience.</summary>
    public bool   ValidateAudience    { get; set; } = true;

    /// <summary>Allowed clock skew for token expiration checks.</summary>
    public System.TimeSpan ClockSkew  { get; set; } = System.TimeSpan.FromMinutes(5);

    /// <summary>How often to refresh the JWKS signing keys.</summary>
    public System.TimeSpan KeyRefreshInterval { get; set; } = System.TimeSpan.FromHours(24);

    // ── Token revocation ─────────────────────────────────────────────────

    /// <summary>
    /// When <c>true</c>, the validator calls the OIDC introspection endpoint
    /// after signature validation to confirm the token has not been revoked.
    /// Requires <see cref="IntrospectionEndpoint"/>, <see cref="ClientId"/>, and
    /// <see cref="ClientSecret"/> to be set.
    /// </summary>
    public bool   EnableRevocationCheck   { get; set; } = false;

    /// <summary>
    /// OIDC token introspection endpoint URL, e.g.
    /// <c>https://login.example.com/oauth/introspect</c>.
    /// Required when <see cref="EnableRevocationCheck"/> is <c>true</c>.
    /// </summary>
    public string? IntrospectionEndpoint  { get; set; }

    /// <summary>Client secret used as the <c>client_secret</c> parameter in introspection requests.</summary>
    public string? ClientSecret           { get; set; }

    /// <summary>
    /// Duration for which a positive introspection result (<c>active=true</c>) is cached.
    /// Capped to the token's remaining lifetime. Defaults to 5 minutes.
    /// </summary>
    public System.TimeSpan RevocationCacheTtl { get; set; } = System.TimeSpan.FromMinutes(5);
}

/// <summary>
/// Identity extracted from a validated token, used for authorization decisions.
/// </summary>
public sealed class StreamIdentity
{
    public string                Subject   { get; set; } = string.Empty;
    public string                Issuer    { get; set; } = string.Empty;
    public IReadOnlyList<string> Roles     { get; set; } = [];
    public IReadOnlyList<string> Scopes    { get; set; } = [];
    public string?               TenantId  { get; set; }
    public IDictionary<string, string> Claims { get; set; } = new Dictionary<string, string>();

    public bool HasScope(string scope) => Scopes.Contains(scope);
    public bool HasRole(string role) => Roles.Contains(role);
}
