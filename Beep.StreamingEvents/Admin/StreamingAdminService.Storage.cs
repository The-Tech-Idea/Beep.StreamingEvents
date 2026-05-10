using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Storage;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // All storage-lifecycle admin methods delegate to the IStreamingAdminStorageService
    // seam so this partial file stays thin.

    public Task<OperationResult<IReadOnlyList<StorageProviderDto>>> GetStorageProvidersAsync(
        CancellationToken ct = default)
        => _storageService.GetStorageProvidersAsync(ct);

    public Task<OperationResult<bool>> TriggerCompactionAsync(
        CancellationToken ct = default)
        => _storageService.TriggerCompactionAsync(ct);

    public Task<OperationResult<IReadOnlyList<SegmentInfoDto>>> GetPartitionSegmentsAsync(
        string topic, int partition, CancellationToken ct = default)
        => _storageService.GetPartitionSegmentsAsync(topic, partition, ct);

    public Task<OperationResult<bool>> DeleteOldSegmentsAsync(
        string topic, int partition, CancellationToken ct = default)
        => _storageService.DeleteOldSegmentsAsync(topic, partition, ct);

    public Task<OperationResult<bool>> SwitchStorageProviderAsync(
        SwitchStorageProviderViewModel vm, CancellationToken ct = default)
        => _storageService.SwitchStorageProviderAsync(vm, ct);

    public Task<OperationResult<MigrationProgressDto>> StartStorageMigrationAsync(
        StorageMigrationViewModel vm, CancellationToken ct = default)
        => _storageService.StartStorageMigrationAsync(vm, ct);

    public Task<OperationResult<bool>> AbortStorageMigrationAsync(
        string migrationId, CancellationToken ct = default)
        => _storageService.AbortStorageMigrationAsync(migrationId, ct);

    public Task<OperationResult<MigrationVerificationDto>> VerifyMigrationAsync(
        string migrationId, CancellationToken ct = default)
        => _storageService.VerifyMigrationAsync(migrationId, ct);

    public Task<OperationResult<IReadOnlyList<BackupInfoDto>>> GetBackupHistoryAsync(
        CancellationToken ct = default)
        => _storageService.GetBackupHistoryAsync(ct);

    public Task<OperationResult<BackupInfoDto>> StartBackupAsync(
        BackupRequestViewModel vm, CancellationToken ct = default)
        => _storageService.StartBackupAsync(vm, ct);

    public Task<OperationResult<bool>> RestoreBackupAsync(
        RestoreRequestViewModel vm, CancellationToken ct = default)
        => _storageService.RestoreBackupAsync(vm, ct);

    public Task<OperationResult<bool>> DeleteBackupAsync(
        string backupId, CancellationToken ct = default)
        => _storageService.DeleteBackupAsync(backupId, ct);

    public Task<OperationResult<TierDistributionDto>> GetTierDistributionAsync(
        string topicName, CancellationToken ct = default)
        => _storageService.GetTierDistributionAsync(topicName, ct);

    public Task<OperationResult<TierMigrationStatusDto>> GetTierMigrationStatusAsync(
        CancellationToken ct = default)
        => _storageService.GetTierMigrationStatusAsync(ct);

    public Task<OperationResult<bool>> TriggerTierMigrationAsync(
        CancellationToken ct = default)
        => _storageService.TriggerTierMigrationAsync(ct);

    public Task<OperationResult<RetentionMetricsDto>> GetRetentionMetricsAsync(
        CancellationToken ct = default)
        => _storageService.GetRetentionMetricsAsync(ct);

    public Task<OperationResult<TierOverviewDto>> GetTierOverviewAsync(
        CancellationToken ct = default)
        => _storageService.GetTierOverviewAsync(ct);
}