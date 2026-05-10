using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Stores;

/// <summary>SQLite/JSON-backed replacement for InMemoryUserStore.</summary>
public sealed class PersistentUserStore : IUserStore
{
    private readonly IAdminDbContext _db;

    public PersistentUserStore(IAdminDbContext db) => _db = db;

    public async Task<IReadOnlyList<UserAssignmentDto>> ListAsync(CancellationToken ct = default)
    {
        var users = await _db.ListUsersAsync(ct).ConfigureAwait(false);
        return users.Select(u => new UserAssignmentDto
        {
            PrincipalId = u.Id,
            Email       = u.Email,
            Roles       = [u.Role],
            TenantScope = ["*"],
            LastLoginAt = u.LastLoginAt.HasValue ? new DateTimeOffset(u.LastLoginAt.Value) : null,
        }).ToList();
    }

    public async Task UpsertAsync(UserAssignmentDto user, CancellationToken ct = default)
    {
        // UserAssignmentDto maps to the admin_users table but has no password hash.
        // We only update role/tenantScope if the user already exists.
        var existing = await _db.GetUserByIdAsync(user.PrincipalId, ct).ConfigureAwait(false);
        if (existing is null) return; // Security: do not create admin users via generic upsert — use AdminSetupService

        var updated = new Models.AdminUser
        {
            Id          = existing.Id,
            Email       = user.Email,
            DisplayName = existing.DisplayName,
            PasswordHash = existing.PasswordHash,
            Role        = user.Roles.FirstOrDefault() ?? existing.Role,
            IsActive    = existing.IsActive,
            CreatedAt   = existing.CreatedAt,
            LastLoginAt = existing.LastLoginAt,
            FailedLoginAttempts = existing.FailedLoginAttempts,
            LockedUntil = existing.LockedUntil,
        };
        await _db.UpsertUserAsync(updated, ct).ConfigureAwait(false);
    }

    public async Task<bool> RemoveAsync(string principalId, CancellationToken ct = default)
    {
        var user = await _db.GetUserByIdAsync(principalId, ct).ConfigureAwait(false);
        if (user is null) return false;
        await _db.DeleteUserAsync(principalId, ct).ConfigureAwait(false);
        return true;
    }
}
