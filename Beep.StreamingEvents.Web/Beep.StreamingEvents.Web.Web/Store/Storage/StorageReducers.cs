using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Storage;

public static class StorageReducers
{
    // ── Providers ────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadStorageProvidersAction))]
    public static StorageState OnLoad(StorageState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static StorageState OnLoadSuccess(StorageState state, LoadStorageProvidersSuccessAction action) =>
        state with { IsLoading = false, Providers = action.Providers };

    [ReducerMethod]
    public static StorageState OnLoadFailed(StorageState state, LoadStorageProvidersFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static StorageState OnLoadRetentionMetricsSuccess(StorageState state, LoadRetentionMetricsSuccessAction action) =>
        state with { RetentionMetrics = action.Metrics };

    [ReducerMethod]
    public static StorageState OnLoadRetentionMetricsFailed(StorageState state, LoadRetentionMetricsFailedAction action) =>
        state with { Error = action.Error };

    // ── Compaction ────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(TriggerCompactionAction))]
    public static StorageState OnCompact(StorageState state) =>
        state with { IsCompacting = true, Error = null };

    [ReducerMethod(typeof(TriggerCompactionSuccessAction))]
    public static StorageState OnCompactSuccess(StorageState state) =>
        state with { IsCompacting = false };

    [ReducerMethod]
    public static StorageState OnCompactFailed(StorageState state, TriggerCompactionFailedAction action) =>
        state with { IsCompacting = false, Error = action.Error };

    // ── Segments ──────────────────────────────────────────────────────────────
    [ReducerMethod]
    public static StorageState OnSetTopicPartition(StorageState state, SetSelectedTopicPartitionAction action) =>
        state with { SelectedTopic = action.Topic, SelectedPartition = action.Partition, Segments = [] };

    [ReducerMethod(typeof(LoadPartitionSegmentsAction))]
    public static StorageState OnLoadSegments(StorageState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static StorageState OnLoadSegmentsSuccess(StorageState state, LoadPartitionSegmentsSuccessAction action) =>
        state with { IsLoading = false, Segments = action.Segments };

    [ReducerMethod]
    public static StorageState OnLoadSegmentsFailed(StorageState state, LoadPartitionSegmentsFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(DeleteOldSegmentsSuccessAction))]
    public static StorageState OnDeleteSegmentsSuccess(StorageState state) =>
        state with { Segments = [] };

    // ── Provider switch ───────────────────────────────────────────────────────
    [ReducerMethod(typeof(SwitchStorageProviderAction))]
    public static StorageState OnSwitch(StorageState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod(typeof(SwitchStorageProviderSuccessAction))]
    public static StorageState OnSwitchSuccess(StorageState state) =>
        state with { IsLoading = false };

    [ReducerMethod]
    public static StorageState OnSwitchFailed(StorageState state, SwitchStorageProviderFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    // ── Migration ─────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(StartStorageMigrationAction))]
    public static StorageState OnStartMigration(StorageState state) =>
        state with { IsMigrating = true, Error = null };

    [ReducerMethod]
    public static StorageState OnMigrationSuccess(StorageState state, StartStorageMigrationSuccessAction action) =>
        state with { IsMigrating = false, MigrationProgress = action.Progress };

    [ReducerMethod]
    public static StorageState OnMigrationFailed(StorageState state, StartStorageMigrationFailedAction action) =>
        state with { IsMigrating = false, Error = action.Error };

    [ReducerMethod(typeof(AbortStorageMigrationSuccessAction))]
    public static StorageState OnAbortMigrationSuccess(StorageState state) =>
        state with { IsMigrating = false, MigrationProgress = null };

    // ── Backup ────────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadBackupHistoryAction))]
    public static StorageState OnLoadBackups(StorageState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static StorageState OnLoadBackupsSuccess(StorageState state, LoadBackupHistorySuccessAction action) =>
        state with { IsLoading = false, BackupHistory = action.Backups };

    [ReducerMethod]
    public static StorageState OnLoadBackupsFailed(StorageState state, LoadBackupHistoryFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static StorageState OnBackupSuccess(StorageState state, StartBackupSuccessAction action) =>
        state with { BackupHistory = new[] { action.Backup }.Concat(state.BackupHistory).ToList() };

    [ReducerMethod]
    public static StorageState OnDeleteBackupSuccess(StorageState state, DeleteBackupSuccessAction action) =>
        state with { BackupHistory = state.BackupHistory.Where(b => b.BackupId != action.BackupId).ToList() };

    // ── SignalR push: update live migration progress ─────────────────────────
    [ReducerMethod]
    public static StorageState OnPushMigrationProgress(StorageState state, PushMigrationProgressAction action) =>
        state with
        {
            IsMigrating = action.Progress.Status == "Running",
            MigrationProgress = new MigrationProgressDto
            {
                MigrationId    = action.Progress.MigrationId,
                Status         = action.Progress.Status,
                ProgressPercent = action.Progress.PercentComplete,
            }
        };
}

