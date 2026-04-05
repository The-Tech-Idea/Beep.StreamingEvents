using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public interface IAuthConfigStore
{
    Task<AuthConfigDto> GetAsync(CancellationToken ct = default);
    Task UpdateAsync(AuthConfigDto config, CancellationToken ct = default);
}
