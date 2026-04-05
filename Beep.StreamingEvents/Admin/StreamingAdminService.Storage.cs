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

    public async Task<OperationResult<IReadOnlyList<StorageProviderDto>>> GetStorageProvidersAsync(
        CancellationToken ct = default)
        => await _storageService.GetStorageProvidersAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> TriggerCompactionAsync(
        CancellationToken ct = default)
        => await _storageService.TriggerCompactionAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<IReadOnlyList<SegmentInfoDto>>> GetPartitionSegmentsAsync(
        string topic, int partition, CancellationToken ct = default)
        => await _storageService.GetPartitionSegmentsAsync(topic, partition, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> DeleteOldSegmentsAsync(
        string topic, int partition, CancellationToken ct = default)
        => await _storageService.DeleteOldSegmentsAsync(topic, partition, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> SwitchStorageProviderAsync(
        SwitchStorageProviderViewModel vm, CancellationToken ct = default)
        => await _storageService.SwitchStorageProviderAsync(vm, ct).ConfigureAwait(false);

    public async Task<OperationResult<MigrationProgressDto>> StartStorageMigrationAsync(
        StorageMigrationViewModel vm, CancellationToken ct = default)
        => await _storageService.StartStorageMigrationAsync(vm, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> AbortStorageMigrationAsync(
        string migrationId, CancellationToken ct = default)
        => await _storageService.AbortStorageMigrationAsync(migrationId, ct).ConfigureAwait(false);

    public async Task<OperationResult<MigrationVerificationDto>> VerifyMigrationAsync(
        string migrationId, CancellationToken ct = default)
        => await _storageService.VerifyMigrationAsync(migrationId, ct).ConfigureAwait(false);

    public async Task<OperationResult<IReadOnlyList<BackupInfoDto>>> GetBackupHistoryAsync(
        CancellationToken ct = default)
        => await _storageService.GetBackupHistoryAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<BackupInfoDto>> StartBackupAsync(
        BackupRequestViewModel vm, CancellationToken ct = default)
        => await _storageService.StartBackupAsync(vm, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> RestoreBackupAsync(
        RestoreRequestViewModel vm, CancellationToken ct = default)
        => await _storageService.RestoreBackupAsync(vm, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> DeleteBackupAsync(
        string backupId, CancellationToken ct = default)
        => await _storageService.DeleteBackupAsync(backupId, ct).ConfigureAwait(false);

    public async Task<OperationResult<TierDistributionDto>> GetTierDistributionAsync(
        string topicName, CancellationToken ct = default)
        => await _storageService.GetTierDistributionAsync(topicName, ct).ConfigureAwait(false);

    public async Task<OperationResult<TierMigrationStatusDto>> GetTierMigrationStatusAsync(
        CancellationToken ct = default)
        => await _storageService.GetTierMigrationStatusAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> TriggerTierMigrationAsync(
        CancellationToken ct = default)
        => await _storageService.TriggerTierMigrationAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<RetentionMetricsDto>> GetRetentionMetricsAsync(
        CancellationToken ct = default)
        => await _storageService.GetRetentionMetricsAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<TierOverviewDto>> GetTierOverviewAsync(
        CancellationToken ct = default)
        => await _storageService.GetTierOverviewAsync(ct).ConfigureAwait(false);
}