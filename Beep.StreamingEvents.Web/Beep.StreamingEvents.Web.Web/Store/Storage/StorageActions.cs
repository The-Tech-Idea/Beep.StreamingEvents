using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Storage;

// ── Providers ─────────────────────────────────────────────────────────────────
public sealed record LoadStorageProvidersAction;
public sealed record LoadStorageProvidersSuccessAction(IReadOnlyList<StorageProviderDto> Providers);
public sealed record LoadStorageProvidersFailedAction(string Error);
public sealed record LoadRetentionMetricsAction;
public sealed record LoadRetentionMetricsSuccessAction(RetentionMetricsDto Metrics);
public sealed record LoadRetentionMetricsFailedAction(string Error);

// ── Compaction ────────────────────────────────────────────────────────────────
public sealed record TriggerCompactionAction(string TopicName);
public sealed record TriggerCompactionSuccessAction(string TopicName);
public sealed record TriggerCompactionFailedAction(string Error);

// ── Segment viewer ────────────────────────────────────────────────────────────
public sealed record LoadPartitionSegmentsAction(string Topic, int Partition);
public sealed record LoadPartitionSegmentsSuccessAction(IReadOnlyList<SegmentInfoDto> Segments);
public sealed record LoadPartitionSegmentsFailedAction(string Error);
public sealed record DeleteOldSegmentsAction(string Topic, int Partition);
public sealed record DeleteOldSegmentsSuccessAction;
public sealed record DeleteOldSegmentsFailedAction(string Error);
public sealed record SetSelectedTopicPartitionAction(string Topic, int Partition);

// ── Provider switch ───────────────────────────────────────────────────────────
public sealed record SwitchStorageProviderAction(SwitchStorageProviderViewModel Vm);
public sealed record SwitchStorageProviderSuccessAction;
public sealed record SwitchStorageProviderFailedAction(string Error);

// ── Migration ─────────────────────────────────────────────────────────────────
public sealed record StartStorageMigrationAction(StorageMigrationViewModel Vm);
public sealed record StartStorageMigrationSuccessAction(MigrationProgressDto Progress);
public sealed record StartStorageMigrationFailedAction(string Error);
public sealed record AbortStorageMigrationAction(string MigrationId);
public sealed record AbortStorageMigrationSuccessAction;
public sealed record AbortStorageMigrationFailedAction(string Error);

// ── Backup / restore ──────────────────────────────────────────────────────────
public sealed record LoadBackupHistoryAction;
public sealed record LoadBackupHistorySuccessAction(IReadOnlyList<BackupInfoDto> Backups);
public sealed record LoadBackupHistoryFailedAction(string Error);
public sealed record StartBackupAction(BackupRequestViewModel Vm);
public sealed record StartBackupSuccessAction(BackupInfoDto Backup);
public sealed record StartBackupFailedAction(string Error);
public sealed record RestoreBackupAction(RestoreRequestViewModel Vm);
public sealed record RestoreBackupSuccessAction;
public sealed record RestoreBackupFailedAction(string Error);
public sealed record DeleteBackupAction(string BackupId);
public sealed record DeleteBackupSuccessAction(string BackupId);
public sealed record DeleteBackupFailedAction(string Error);

// ── SignalR push ──────────────────────────────────────────────────────────────
public sealed record PushMigrationProgressAction(MigrationProgressViewModel Progress);

