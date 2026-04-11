using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

/// <summary>
/// Persistence contract for storage migration progress tracking.
/// Stores <see cref="MigrationProgressDto"/> records that represent an in-flight or
/// completed storage migration operation, with status and percentage-complete updates.
/// </summary>
public interface IMigrationStore
{
    Task<MigrationProgressDto>  CreateAsync(MigrationProgressDto entry, CancellationToken ct = default);
    Task<MigrationProgressDto?> GetAsync(string migrationId, CancellationToken ct = default);
    Task UpdateStatusAsync(string migrationId, string status, CancellationToken ct = default);
    Task UpdateProgressAsync(string migrationId, int percentComplete, CancellationToken ct = default);
}
