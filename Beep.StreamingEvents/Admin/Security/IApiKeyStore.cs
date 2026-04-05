using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public interface IApiKeyStore
{
    /// <summary>Returns the record if the raw key is valid, not expired, and not revoked; otherwise null.</summary>
    Task<ApiKeyRecord?>             ValidateAsync(string rawKey, CancellationToken ct = default);
    Task<IReadOnlyList<ApiKeyDto>>  ListAsync(CancellationToken ct = default);
    Task<GenerateApiKeyResultDto>   CreateAsync(GenerateApiKeyModel model, CancellationToken ct = default);
    Task<bool>                      RevokeAsync(string keyId, CancellationToken ct = default);
}
