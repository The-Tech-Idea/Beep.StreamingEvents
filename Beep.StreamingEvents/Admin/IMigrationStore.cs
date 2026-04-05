using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public interface IMigrationStore
{
    Task<MigrationProgressDto>  CreateAsync(MigrationProgressDto entry, CancellationToken ct = default);
    Task<MigrationProgressDto?> GetAsync(string migrationId, CancellationToken ct = default);
    Task UpdateStatusAsync(string migrationId, string status, CancellationToken ct = default);
    Task UpdateProgressAsync(string migrationId, int percentComplete, CancellationToken ct = default);
}
