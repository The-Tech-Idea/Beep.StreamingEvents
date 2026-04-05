namespace Beep.StreamingEvents.Web.ApiService.Constants;

/// <summary>
/// Well-known configuration key paths used throughout the ApiService.
/// </summary>
public static class ConfigurationKeys
{
    // ── Authentication ───────────────────────────────────────────────────────
    /// <summary>Auth scheme: None | Jwt | Oidc</summary>
    public const string AuthMode = "Auth:Mode";

    /// <summary>JWT Bearer authority (issuer URL).</summary>
    public const string JwtAuthority = "Auth:Jwt:Authority";

    /// <summary>JWT audience claim value.</summary>
    public const string JwtAudience = "Auth:Jwt:Audience";

    /// <summary>OIDC authority URL.</summary>
    public const string OidcAuthority = "Auth:Oidc:Authority";

    /// <summary>OIDC client identifier.</summary>
    public const string OidcClientId = "Auth:Oidc:ClientId";

    // ── Streaming node ───────────────────────────────────────────────────────
    /// <summary>Path to the streaming node .properties file.</summary>
    public const string StreamingConfigPath = "Streaming:ConfigPath";

    /// <summary>Maximum events stored in the in-memory window per stream.</summary>
    public const string StreamingWindowSize = "Streaming:WindowSize";

    // ── CORS ─────────────────────────────────────────────────────────────────
    /// <summary>Comma-separated list of additional allowed CORS origins.</summary>
    public const string CorsAllowedOrigins = "Cors:AllowedOrigins";

    // ── Health checks ────────────────────────────────────────────────────────
    /// <summary>Liveness / readiness probe path exposed by ServiceDefaults.</summary>
    public const string HealthCheckPath = "/health";
}
