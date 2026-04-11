using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

/// <summary>
/// Persistence contract for the streaming admin authentication configuration (<see cref="AuthConfigDto"/>).
/// Supports reading and updating the active auth mode, OIDC config, and related settings.
/// </summary>
public interface IAuthConfigStore
{
    Task<AuthConfigDto> GetAsync(CancellationToken ct = default);
    Task UpdateAsync(AuthConfigDto config, CancellationToken ct = default);
}
