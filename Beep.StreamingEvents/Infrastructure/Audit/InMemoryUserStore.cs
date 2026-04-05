using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;

/// <summary>
/// Thread-safe in-memory user assignment store keyed by PrincipalId.
/// </summary>
public sealed class InMemoryUserStore : IUserStore
{
    private readonly ConcurrentDictionary<string, UserAssignmentDto> _users = new();

    public Task<IReadOnlyList<UserAssignmentDto>> ListAsync(CancellationToken ct = default)
    {
        IReadOnlyList<UserAssignmentDto> list = _users.Values.ToList();
        return Task.FromResult(list);
    }

    public Task UpsertAsync(UserAssignmentDto user, CancellationToken ct = default)
    {
        _users[user.PrincipalId] = user;
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string principalId, CancellationToken ct = default)
    {
        var removed = _users.TryRemove(principalId, out _);
        return Task.FromResult(removed);
    }
}
