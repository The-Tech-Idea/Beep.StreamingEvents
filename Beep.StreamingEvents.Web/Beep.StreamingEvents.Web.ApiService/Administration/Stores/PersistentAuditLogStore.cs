using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Stores;

/// <summary>SQLite/JSON-backed replacement for InMemoryAuditLogStore.</summary>
public sealed class PersistentAuditLogStore : IAuditLogStore
{
    private readonly IAdminDbContext _db;

    public PersistentAuditLogStore(IAdminDbContext db) => _db = db;

    public Task AppendAsync(AuditLogEntryDto entry, CancellationToken ct = default)
        => _db.AppendAuditLogAsync(entry, ct);

    public Task<(IReadOnlyList<AuditLogEntryDto> Items, int TotalCount)> QueryAsync(
        AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default)
        => _db.QueryAuditLogAsync(filter, page, pageSize, ct);

    public Task<int> CountAsync(AuditLogFilter filter, CancellationToken ct = default)
        => _db.CountAuditLogAsync(filter, ct);
}
