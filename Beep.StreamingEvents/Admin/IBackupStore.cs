using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public interface IBackupStore
{
    Task<IReadOnlyList<BackupInfoDto>> ListAsync(CancellationToken ct = default);
    Task<BackupInfoDto>                CreateAsync(BackupInfoDto entry, CancellationToken ct = default);
    Task<BackupInfoDto?>               GetAsync(string backupId, CancellationToken ct = default);
    Task<bool>                         DeleteAsync(string backupId, CancellationToken ct = default);
    Task UpdateStatusAsync(string backupId, string status, CancellationToken ct = default);
}
