namespace Beep.StreamingEvents.Web.ApiService.Administration.Models;

/// <summary>Hashed refresh token stored in the DB — raw token is never persisted.</summary>
public sealed class AdminRefreshToken
{
    public string   Id         { get; set; } = Guid.NewGuid().ToString();
    public string   UserId     { get; set; } = string.Empty;
    /// <summary>SHA-256 of the opaque token returned to the client.</summary>
    public string   TokenHash  { get; set; } = string.Empty;
    public DateTime ExpiresAt  { get; set; }
    public bool     IsRevoked  { get; set; }
}
