using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

/// <summary>
/// Persistence contract for user role assignments in the admin security layer.
/// Supports listing all users, upserting role/scope assignments, and removing access by principal ID.
/// </summary>
public interface IUserStore
{
    Task<IReadOnlyList<UserAssignmentDto>> ListAsync(CancellationToken ct = default);
    Task UpsertAsync(UserAssignmentDto user, CancellationToken ct = default);
    Task<bool> RemoveAsync(string principalId, CancellationToken ct = default);
}
