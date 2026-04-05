using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Stores;

/// <summary>SQLite/JSON-backed replacement for InMemoryAuthConfigStore.</summary>
public sealed class PersistentAuthConfigStore : IAuthConfigStore
{
    private readonly IAdminDbContext _db;

    public PersistentAuthConfigStore(IAdminDbContext db) => _db = db;

    public Task<AuthConfigDto> GetAsync(CancellationToken ct = default)
        => _db.GetAuthConfigAsync(ct);

    public Task UpdateAsync(AuthConfigDto config, CancellationToken ct = default)
        => _db.SaveAuthConfigAsync(config, ct);
}
