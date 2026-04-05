using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Storage;

/// <summary>
/// Internal seam that owns all storage-lifecycle admin operations: provider information,
/// backup/restore, migration, tiered-storage, and retention.  Extracted from
/// <see cref="StreamingAdminService"/> so the root constructor no longer needs direct
/// dependencies on <see cref="IBackupStore"/>, <see cref="IMigrationStore"/>, and the
/// optional tier/retention services.
/// </summary>
public interface IStreamingAdminStorageService
{
    // ── Provider ──────────────────────────────────────────────────────────

    Task<OperationResult<IReadOnlyList<StorageProviderDto>>> GetStorageProvidersAsync(
        CancellationToken ct = default);

    Task<OperationResult<bool>> TriggerCompactionAsync(
        CancellationToken ct = default);

    Task<OperationResult<IReadOnlyList<SegmentInfoDto>>> GetPartitionSegmentsAsync(
        string topic, int partition, CancellationToken ct = default);

    Task<OperationResult<bool>> DeleteOldSegmentsAsync(
        string topic, int partition, CancellationToken ct = default);

    Task<OperationResult<bool>> SwitchStorageProviderAsync(
        SwitchStorageProviderViewModel vm, CancellationToken ct = default);

    // ── Migration ─────────────────────────────────────────────────────────

    Task<OperationResult<MigrationProgressDto>> StartStorageMigrationAsync(
        StorageMigrationViewModel vm, CancellationToken ct = default);

    Task<OperationResult<bool>> AbortStorageMigrationAsync(
        string migrationId, CancellationToken ct = default);

    Task<OperationResult<MigrationVerificationDto>> VerifyMigrationAsync(
        string migrationId, CancellationToken ct = default);

    // ── Backup ────────────────────────────────────────────────────────────

    Task<OperationResult<IReadOnlyList<BackupInfoDto>>> GetBackupHistoryAsync(
        CancellationToken ct = default);

    Task<OperationResult<BackupInfoDto>> StartBackupAsync(
        BackupRequestViewModel vm, CancellationToken ct = default);

    Task<OperationResult<bool>> RestoreBackupAsync(
        RestoreRequestViewModel vm, CancellationToken ct = default);

    Task<OperationResult<bool>> DeleteBackupAsync(
        string backupId, CancellationToken ct = default);

    // ── Tiered Storage ────────────────────────────────────────────────────

    Task<OperationResult<TierDistributionDto>> GetTierDistributionAsync(
        string topicName, CancellationToken ct = default);

    Task<OperationResult<TierMigrationStatusDto>> GetTierMigrationStatusAsync(
        CancellationToken ct = default);

    Task<OperationResult<bool>> TriggerTierMigrationAsync(
        CancellationToken ct = default);

    Task<OperationResult<TierOverviewDto>> GetTierOverviewAsync(
        CancellationToken ct = default);

    // ── Retention ─────────────────────────────────────────────────────────

    Task<OperationResult<RetentionMetricsDto>> GetRetentionMetricsAsync(
        CancellationToken ct = default);

    // ── Optional service wiring ───────────────────────────────────────────

    bool HasTierMigrationService { get; }
    bool HasRetentionService { get; }

    void SetTierMigrationService(ITierMigrationService service);
    void SetRetentionService(RetentionEnforcementService service);
}
