using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

/// <summary>Append-only audit log store. No delete or update operations are exposed.</summary>
public interface IAuditLogStore
{
    Task AppendAsync(AuditLogEntryDto entry, CancellationToken ct = default);

    Task<(IReadOnlyList<AuditLogEntryDto> Items, int TotalCount)> QueryAsync(
        AuditLogFilter filter,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<int> CountAsync(AuditLogFilter filter, CancellationToken ct = default);
}
