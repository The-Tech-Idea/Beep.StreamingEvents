namespace Beep.StreamingEvents.Web.ApiService.Administration.Models;

/// <summary>Represents a local admin account stored in the persistence layer.</summary>
public sealed class AdminUser
{
    public string   Id                    { get; set; } = Guid.NewGuid().ToString();
    public string   Email                 { get; set; } = string.Empty;
    public string   DisplayName           { get; set; } = string.Empty;
    public string   PasswordHash          { get; set; } = string.Empty;
    public string   Role                  { get; set; } = AdminRoles.Viewer;
    public bool     IsActive              { get; set; } = true;
    public DateTime CreatedAt             { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt          { get; set; }
    public int      FailedLoginAttempts   { get; set; }
    public DateTime? LockedUntil          { get; set; }
}
