namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public sealed class AdminSetupDraftState
{
    public string Provider { get; private set; } = "sqlite";
    public string DbPath { get; private set; } = string.Empty;
    public string AdminEmail { get; private set; } = string.Empty;
    public string AdminDisplayName { get; private set; } = string.Empty;
    public string AuthMode { get; private set; } = "local";
    public string JwtSecret { get; private set; } = string.Empty;
    public string OidcAuthority { get; private set; } = string.Empty;
    public string OidcClientId { get; private set; } = string.Empty;

    public bool HasStep1 { get; private set; }
    public bool HasStep2 { get; private set; }
    public bool HasStep3 { get; private set; }
    public bool HasAnyDraft => HasStep1 || HasStep2 || HasStep3;

    public void SaveStep1(string provider, string? dbPath)
    {
        Provider = string.IsNullOrWhiteSpace(provider) ? "sqlite" : provider;
        DbPath = dbPath?.Trim() ?? string.Empty;
        HasStep1 = true;
    }

    public void SaveStep2(string adminEmail, string? adminDisplayName)
    {
        AdminEmail = adminEmail.Trim();
        AdminDisplayName = adminDisplayName?.Trim() ?? string.Empty;
        HasStep2 = true;
    }

    public void SaveStep3(string authMode, string? jwtSecret, string? oidcAuthority, string? oidcClientId)
    {
        AuthMode = string.IsNullOrWhiteSpace(authMode) ? "local" : authMode;
        JwtSecret = jwtSecret?.Trim() ?? string.Empty;
        OidcAuthority = oidcAuthority?.Trim() ?? string.Empty;
        OidcClientId = oidcClientId?.Trim() ?? string.Empty;
        HasStep3 = true;
    }
}