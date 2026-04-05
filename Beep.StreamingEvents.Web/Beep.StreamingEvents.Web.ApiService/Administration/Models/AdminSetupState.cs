namespace Beep.StreamingEvents.Web.ApiService.Administration.Models;

/// <summary>Singleton row that records whether first-run setup has been completed.</summary>
public sealed class AdminSetupState
{
    public string   Id            { get; set; } = "singleton";
    public bool     IsComplete    { get; set; }
    public DateTime? CompletedAt  { get; set; }
    public string   SchemaVersion { get; set; } = "1";
    public string   AuthMode      { get; set; } = AdminAuthModes.Local;
    public string   DbProvider    { get; set; } = "sqlite";
    public string   DbPath        { get; set; } = "./beep-admin/admin.db";
    /// <summary>Auto-generated JWT signing secret (base64-encoded 64-byte key). Never written to appsettings.json.</summary>
    public string?  JwtSecret     { get; set; }
    public string?  OidcAuthority { get; set; }
    public string?  OidcClientId  { get; set; }
}
