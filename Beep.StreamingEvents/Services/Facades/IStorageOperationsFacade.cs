using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>
/// Facade for storage operations — migrate, backup, and restore stream storage providers.
/// All operations support optional progress reporting and return typed statistics wrapped
/// in <see cref="OperatorActionResult{T}"/>.
/// </summary>
public interface IStorageOperationsFacade
{
    Task<OperatorActionResult<StorageMigrationService.MigrationStats>> MigrateAsync(
        StorageMigrationRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default);

    Task<OperatorActionResult<StorageBackupService.BackupStats>> BackupAsync(
        StorageBackupRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default);

    Task<OperatorActionResult<StorageRestoreService.RestoreStats>> RestoreAsync(
        StorageRestoreRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default);
}