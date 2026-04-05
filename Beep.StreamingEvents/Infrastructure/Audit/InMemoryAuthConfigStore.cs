using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;

/// <summary>
/// Thread-safe in-memory auth config store.
/// Defaults to <c>Mode = "Disabled"</c> (fail-closed — authentication is required until
/// explicitly configured otherwise).
/// </summary>
/// <remarks>
/// <para><b>P7-04 G-5 – Mode is free string:</b> <see cref="AuthConfigDto.Mode"/> is a
/// plain <c>string</c>.  The <c>AuthMode</c> constants define well-known values
/// (<c>Disabled</c>, <c>OAuth2</c>, <c>ApiKey</c>), but the store does not validate that
/// the supplied value matches a known mode.</para>
/// </remarks>
public sealed class InMemoryAuthConfigStore : IAuthConfigStore
{
    private volatile AuthConfigDto _current = new AuthConfigDto { Mode = "Disabled" };

    public Task<AuthConfigDto> GetAsync(CancellationToken ct = default)
        => Task.FromResult(_current);

    public Task UpdateAsync(AuthConfigDto config, CancellationToken ct = default)
    {
        _current = config;
        return Task.CompletedTask;
    }
}
