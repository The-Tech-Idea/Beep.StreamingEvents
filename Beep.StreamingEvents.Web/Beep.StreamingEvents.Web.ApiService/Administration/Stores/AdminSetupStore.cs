using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using Beep.StreamingEvents.Web.ApiService.Administration.Models;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Stores;

public interface IAdminSetupStore
{
    Task<AdminSetupState> GetStateAsync(CancellationToken ct = default);
    Task SaveStateAsync(AdminSetupState state, CancellationToken ct = default);
}

public sealed class AdminSetupStore : IAdminSetupStore
{
    private readonly IAdminDbContext _db;

    public AdminSetupStore(IAdminDbContext db) => _db = db;

    public Task<AdminSetupState> GetStateAsync(CancellationToken ct = default)
        => _db.GetSetupStateAsync(ct);

    public Task SaveStateAsync(AdminSetupState state, CancellationToken ct = default)
        => _db.SaveSetupStateAsync(state, ct);
}
