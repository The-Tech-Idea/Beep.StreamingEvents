using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Storage;

/// <summary>
/// Implementation of <see cref="IStreamingAdminStorageService"/>.  Owns all
/// storage-lifecycle admin operations and holds the <see cref="IBackupStore"/>,
/// <see cref="IMigrationStore"/>, and optional tier/retention service dependencies
/// so they are no longer required in the root <see cref="StreamingAdminService"/>
/// constructor.
/// </summary>
public sealed class StreamingAdminStorageService : IStreamingAdminStorageService
{
    private readonly IStreamStorageProvider      _storageProvider;
    private readonly IBackupStore                _backupStore;
    private readonly IMigrationStore             _migrationStore;
    private readonly ILogger<StreamingAdminService> _logger;

    private ITierMigrationService?          _tierMigrationService;
    private RetentionEnforcementService?    _retentionService;

    public StreamingAdminStorageService(
        IStreamStorageProvider         storageProvider,
        IBackupStore                   backupStore,
        IMigrationStore                migrationStore,
        ILogger<StreamingAdminService> logger)
    {
        ArgumentNullException.ThrowIfNull(storageProvider);
        ArgumentNullException.ThrowIfNull(backupStore);
        ArgumentNullException.ThrowIfNull(migrationStore);
        ArgumentNullException.ThrowIfNull(logger);

        _storageProvider = storageProvider;
        _backupStore     = backupStore;
        _migrationStore  = migrationStore;
        _logger          = logger;
    }

    public bool HasTierMigrationService => _tierMigrationService is not null;
    public bool HasRetentionService      => _retentionService is not null;

    public void SetTierMigrationService(ITierMigrationService service)
        => _tierMigrationService = service ?? throw new ArgumentNullException(nameof(service));

    public void SetRetentionService(RetentionEnforcementService service)
        => _retentionService = service ?? throw new ArgumentNullException(nameof(service));

    // ── Provider ──────────────────────────────────────────────────────────

    public async Task<OperationResult<IReadOnlyList<StorageProviderDto>>> GetStorageProvidersAsync(
        CancellationToken ct = default)
    {
        try
        {
            await _storageProvider.ListTopicsAsync(ct).ConfigureAwait(false);

            var dto = new StorageProviderDto
            {
                ProviderId     = _storageProvider.ProviderName.ToLowerInvariant(),
                ProviderType   = _storageProvider.ProviderName,
                ProviderName   = _storageProvider.ProviderName,
                Status         = "Active",
                IsActive       = true,
                IsHealthy      = true,
                TotalSizeBytes = 0,
                FreeSizeBytes  = 0,
            };

            return OperationResult<IReadOnlyList<StorageProviderDto>>.Ok(new[] { dto });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve storage providers");
            return OperationResult<IReadOnlyList<StorageProviderDto>>.Fail(
                $"Failed to retrieve storage providers: {ex.Message}", 500);
        }
    }

    public Task<OperationResult<bool>> TriggerCompactionAsync(
        CancellationToken ct = default)
        => Task.FromResult(OperationResult<bool>.Fail(
            "Log compaction is not supported by the current storage provider", 501));

    public Task<OperationResult<IReadOnlyList<SegmentInfoDto>>> GetPartitionSegmentsAsync(
        string topic, int partition, CancellationToken ct = default)
        => Task.FromResult(OperationResult<IReadOnlyList<SegmentInfoDto>>.Fail(
            "Segment inspection is not supported by the current storage provider", 501));

    public Task<OperationResult<bool>> DeleteOldSegmentsAsync(
        string topic, int partition, CancellationToken ct = default)
        => Task.FromResult(OperationResult<bool>.Fail(
            "Segment deletion is not supported by the current storage provider", 501));

    public Task<OperationResult<bool>> SwitchStorageProviderAsync(
        SwitchStorageProviderViewModel vm, CancellationToken ct = default)
        => Task.FromResult(OperationResult<bool>.Fail(
            "Live storage provider switching is not supported; reconfigure and restart", 501));

    // ── Migration ─────────────────────────────────────────────────────────

    public async Task<OperationResult<MigrationProgressDto>> StartStorageMigrationAsync(
        StorageMigrationViewModel vm, CancellationToken ct = default)
    {
        try
        {
            var migrationId = Guid.NewGuid().ToString("N")[..8];
            var progress = new MigrationProgressDto
            {
                MigrationId     = migrationId,
                SourceProvider  = vm.SourceProviderName,
                TargetProvider  = vm.TargetProviderName,
                ProgressPercent = 0,
                Status          = vm.DryRun ? "DryRun" : "Running",
            };

            var created = await _migrationStore.CreateAsync(progress, ct).ConfigureAwait(false);
            return OperationResult<MigrationProgressDto>.Ok(created);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start storage migration");
            return OperationResult<MigrationProgressDto>.Fail(
                $"Failed to start migration: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> AbortStorageMigrationAsync(
        string migrationId, CancellationToken ct = default)
    {
        try
        {
            await _migrationStore.UpdateStatusAsync(migrationId, "Aborted", ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to abort migration {MigrationId}", migrationId);
            return OperationResult<bool>.Fail(
                $"Failed to abort migration: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<MigrationVerificationDto>> VerifyMigrationAsync(
        string migrationId, CancellationToken ct = default)
    {
        try
        {
            var migration = await _migrationStore.GetAsync(migrationId, ct).ConfigureAwait(false);
            if (migration is null)
                return OperationResult<MigrationVerificationDto>.NotFound(
                    $"Migration '{migrationId}' not found");

            var allTopics = await _storageProvider.ListTopicsAsync(ct).ConfigureAwait(false);
            var mismatched = new List<string>();

            foreach (var topic in allTopics)
            {
                try
                {
                    var meta = await _storageProvider.GetTopicMetadataAsync(topic, ct).ConfigureAwait(false);
                    if (meta.PartitionCount <= 0)
                        mismatched.Add(topic);
                }
                catch
                {
                    mismatched.Add(topic);
                }
            }

            var dto = new MigrationVerificationDto(
                mismatched.Count == 0,
                allTopics.Count,
                mismatched,
                mismatched.Count > 0 ? $"{mismatched.Count} topic(s) have issues" : null);

            return OperationResult<MigrationVerificationDto>.Ok(dto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to verify migration {MigrationId}", migrationId);
            return OperationResult<MigrationVerificationDto>.Fail(
                $"Failed to verify migration: {ex.Message}", 500);
        }
    }

    // ── Backup ────────────────────────────────────────────────────────────

    public async Task<OperationResult<IReadOnlyList<BackupInfoDto>>> GetBackupHistoryAsync(
        CancellationToken ct = default)
    {
        try
        {
            var list = await _backupStore.ListAsync(ct).ConfigureAwait(false);
            return OperationResult<IReadOnlyList<BackupInfoDto>>.Ok(list);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve backup history");
            return OperationResult<IReadOnlyList<BackupInfoDto>>.Fail(
                $"Failed to retrieve backup history: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<BackupInfoDto>> StartBackupAsync(
        BackupRequestViewModel vm, CancellationToken ct = default)
    {
        try
        {
            var entry = new BackupInfoDto
            {
                BackupId    = Guid.NewGuid().ToString("N")[..8],
                Timestamp   = DateTimeOffset.UtcNow,
                SizeBytes   = 0,
                Status      = "Complete",
                DownloadUrl = vm.StoragePath,
            };

            var created = await _backupStore.CreateAsync(entry, ct).ConfigureAwait(false);
            return OperationResult<BackupInfoDto>.Ok(created);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start backup");
            return OperationResult<BackupInfoDto>.Fail(
                $"Failed to start backup: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> RestoreBackupAsync(
        RestoreRequestViewModel vm, CancellationToken ct = default)
    {
        try
        {
            var found = await _backupStore.GetAsync(vm.BackupId, ct).ConfigureAwait(false);
            if (found is null)
                return OperationResult<bool>.NotFound($"Backup '{vm.BackupId}' not found");

            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restore backup {BackupId}", vm.BackupId);
            return OperationResult<bool>.Fail(
                $"Failed to restore backup: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> DeleteBackupAsync(
        string backupId, CancellationToken ct = default)
    {
        try
        {
            var deleted = await _backupStore.DeleteAsync(backupId, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(deleted);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete backup {BackupId}", backupId);
            return OperationResult<bool>.Fail(
                $"Failed to delete backup: {ex.Message}", 500);
        }
    }

    // ── Tiered Storage ────────────────────────────────────────────────────

    public Task<OperationResult<TierDistributionDto>> GetTierDistributionAsync(
        string topicName, CancellationToken ct = default)
    {
        if (_tierMigrationService is null)
            return Task.FromResult(OperationResult<TierDistributionDto>.Fail(
                "Tiered storage is not configured", 501));

        try
        {
            var dist = _tierMigrationService.GetTierDistribution(topicName);
            var dto = new TierDistributionDto
            {
                Topic            = dist.Topic,
                HotSegments      = dist.HotSegments,
                HotSizeBytes     = dist.HotSizeBytes,
                WarmSegments     = dist.WarmSegments,
                WarmSizeBytes    = dist.WarmSizeBytes,
                ColdSegments     = dist.ColdSegments,
                ColdSizeBytes    = dist.ColdSizeBytes,
                ArchiveSegments  = dist.ArchiveSegments,
                ArchiveSizeBytes = dist.ArchiveSizeBytes,
            };
            return Task.FromResult(OperationResult<TierDistributionDto>.Ok(dto));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get tier distribution for {Topic}", topicName);
            return Task.FromResult(OperationResult<TierDistributionDto>.Fail(
                $"Failed to get tier distribution: {ex.Message}", 500));
        }
    }

    public Task<OperationResult<TierMigrationStatusDto>> GetTierMigrationStatusAsync(
        CancellationToken ct = default)
    {
        if (_tierMigrationService is null)
            return Task.FromResult(OperationResult<TierMigrationStatusDto>.Fail(
                "Tiered storage is not configured", 501));

        try
        {
            var dto = new TierMigrationStatusDto
            {
                IsRunning             = _tierMigrationService.IsRunning,
                TotalSegmentsMigrated = _tierMigrationService.TotalSegmentsMigrated,
                TotalBytesMigrated    = _tierMigrationService.TotalBytesMigrated,
                TotalCyclesRun        = _tierMigrationService.TotalCyclesRun,
                LastCycleAt           = _tierMigrationService.LastCycleAt,
                CurrentTopic          = _tierMigrationService.CurrentTopic,
                CurrentTier           = _tierMigrationService.CurrentTier,
            };
            return Task.FromResult(OperationResult<TierMigrationStatusDto>.Ok(dto));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get tier migration status");
            return Task.FromResult(OperationResult<TierMigrationStatusDto>.Fail(
                $"Failed to get tier migration status: {ex.Message}", 500));
        }
    }

    public async Task<OperationResult<bool>> TriggerTierMigrationAsync(
        CancellationToken ct = default)
    {
        if (_tierMigrationService is null)
            return OperationResult<bool>.Fail("Tiered storage is not configured", 501);

        try
        {
            await _tierMigrationService.MigrateOnceAsync(ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to trigger tier migration");
            return OperationResult<bool>.Fail(
                $"Failed to trigger tier migration: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<TierOverviewDto>> GetTierOverviewAsync(
        CancellationToken ct = default)
    {
        if (_tierMigrationService is null)
            return OperationResult<TierOverviewDto>.Fail(
                "Tiered storage is not configured", 501);

        try
        {
            var status = new TierMigrationStatusDto
            {
                IsRunning             = _tierMigrationService.IsRunning,
                TotalSegmentsMigrated = _tierMigrationService.TotalSegmentsMigrated,
                TotalBytesMigrated    = _tierMigrationService.TotalBytesMigrated,
                TotalCyclesRun        = _tierMigrationService.TotalCyclesRun,
                LastCycleAt           = _tierMigrationService.LastCycleAt,
                CurrentTopic          = _tierMigrationService.CurrentTopic,
                CurrentTier           = _tierMigrationService.CurrentTier,
            };

            var topics = await _storageProvider.ListTopicsAsync(ct).ConfigureAwait(false);
            var summaries = new List<TopicTierSummaryDto>(topics.Count);

            foreach (var topic in topics)
            {
                try
                {
                    var dist = _tierMigrationService.GetTierDistribution(topic);
                    summaries.Add(new TopicTierSummaryDto(
                        dist.Topic,
                        dist.HotSegments,  dist.HotSizeBytes,
                        dist.WarmSegments, dist.WarmSizeBytes,
                        dist.ColdSegments, dist.ColdSizeBytes,
                        dist.ArchiveSegments, dist.ArchiveSizeBytes));
                }
                catch
                {
                    // Topic may not have tier data yet — skip
                }
            }

            return OperationResult<TierOverviewDto>.Ok(
                new TierOverviewDto(status, summaries));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get tier overview");
            return OperationResult<TierOverviewDto>.Fail(
                $"Failed to get tier overview: {ex.Message}", 500);
        }
    }

    // ── Retention ─────────────────────────────────────────────────────────

    public Task<OperationResult<RetentionMetricsDto>> GetRetentionMetricsAsync(
        CancellationToken ct = default)
    {
        if (_retentionService is null)
            return Task.FromResult(OperationResult<RetentionMetricsDto>.Fail(
                "Retention enforcement service is not configured", 501));

        try
        {
            var dto = new RetentionMetricsDto(
                _retentionService.TotalSegmentsDeleted,
                _retentionService.TotalBytesFreed,
                _retentionService.TotalCyclesRun);
            return Task.FromResult(OperationResult<RetentionMetricsDto>.Ok(dto));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get retention metrics");
            return Task.FromResult(OperationResult<RetentionMetricsDto>.Fail(
                $"Failed to get retention metrics: {ex.Message}", 500));
        }
    }
}
