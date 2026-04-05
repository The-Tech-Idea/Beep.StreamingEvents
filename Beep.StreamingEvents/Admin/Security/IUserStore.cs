using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public interface IUserStore
{
    Task<IReadOnlyList<UserAssignmentDto>> ListAsync(CancellationToken ct = default);
    Task UpsertAsync(UserAssignmentDto user, CancellationToken ct = default);
    Task<bool> RemoveAsync(string principalId, CancellationToken ct = default);
}
