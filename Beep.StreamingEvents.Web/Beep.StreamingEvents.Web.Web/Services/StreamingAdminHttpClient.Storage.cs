using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<IReadOnlyList<StorageProviderDto>>> GetStorageProvidersAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<StorageProviderDto>>("/api/v1/storage/providers", ct);

    public Task<OperationResult<RetentionMetricsDto>> GetRetentionMetricsAsync(CancellationToken ct = default)
        => GetAsync<RetentionMetricsDto>("/api/v1/storage/retention/metrics", ct);

    public Task<OperationResult<bool>> TriggerCompactionAsync(string topicName, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/storage/{Uri.EscapeDataString(topicName)}/compact", new { }, ct);

    public Task<OperationResult<IReadOnlyList<SegmentInfoDto>>> GetPartitionSegmentsAsync(string topic, int partition, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<SegmentInfoDto>>($"/api/v1/storage/partitions/{Uri.EscapeDataString(topic)}/{partition}", ct);

    public Task<OperationResult<bool>> DeleteOldSegmentsAsync(string topic, int partition, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/storage/partitions/{Uri.EscapeDataString(topic)}/{partition}/old", ct);

    public Task<OperationResult<bool>> SwitchStorageProviderAsync(SwitchStorageProviderViewModel vm, CancellationToken ct = default)
        => PostAsync<SwitchStorageProviderViewModel, bool>("/api/v1/storage/switch", vm, ct);

    public Task<OperationResult<MigrationProgressDto>> StartStorageMigrationAsync(StorageMigrationViewModel vm, CancellationToken ct = default)
        => PostAsync<StorageMigrationViewModel, MigrationProgressDto>("/api/v1/storage/migrate", vm, ct);

    public Task<OperationResult<bool>> AbortStorageMigrationAsync(string migrationId, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/storage/migrate/{Uri.EscapeDataString(migrationId)}", ct);

    public Task<OperationResult<IReadOnlyList<BackupInfoDto>>> GetBackupHistoryAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<BackupInfoDto>>("/api/v1/storage/backups", ct);

    public Task<OperationResult<BackupInfoDto>> StartBackupAsync(BackupRequestViewModel vm, CancellationToken ct = default)
        => PostAsync<BackupRequestViewModel, BackupInfoDto>("/api/v1/storage/backups", vm, ct);

    public Task<OperationResult<bool>> RestoreBackupAsync(RestoreRequestViewModel vm, CancellationToken ct = default)
        => PostAsync<RestoreRequestViewModel, bool>($"/api/v1/storage/backups/{Uri.EscapeDataString(vm.BackupId)}/restore", vm, ct);

    public Task<OperationResult<bool>> DeleteBackupAsync(string backupId, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/storage/backups/{Uri.EscapeDataString(backupId)}", ct);
}

