namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

/// <summary>
/// Allowed values for <see cref="AuthConfigDto.Mode"/>.
/// These values are compared case-insensitively in all runtime code.
/// See <c>Docs/AuthAlignment.md</c> for the full auth layer diagram.
/// </summary>
public static class AuthMode
{
    public const string Disabled = "Disabled";
    public const string Jwt      = "JWT";
    public const string ApiKey   = "ApiKey";
    public const string OAuth2   = "OAuth2";
    public const string Oidc     = "OIDC";
}
