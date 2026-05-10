using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Storage;

public sealed class StorageEffects(IStreamingAdminClient client)
{
    [EffectMethod(typeof(LoadStorageProvidersAction))]
    public async Task HandleLoad(IDispatcher dispatcher)
    {
        var result = await client.GetStorageProvidersAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadStorageProvidersSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadStorageProvidersFailedAction(result.ErrorMessage ?? "Failed to load storage providers"));
    }

    [EffectMethod(typeof(LoadRetentionMetricsAction))]
    public async Task HandleLoadRetentionMetrics(IDispatcher dispatcher)
    {
        var result = await client.GetRetentionMetricsAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadRetentionMetricsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadRetentionMetricsFailedAction(result.ErrorMessage ?? "Failed to load retention metrics"));
    }

    [EffectMethod]
    public async Task HandleCompact(TriggerCompactionAction action, IDispatcher dispatcher)
    {
        var result = await client.TriggerCompactionAsync(action.TopicName).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new TriggerCompactionSuccessAction(action.TopicName));
        else
            dispatcher.Dispatch(new TriggerCompactionFailedAction(result.ErrorMessage ?? "Failed to trigger compaction"));
    }

    [EffectMethod]
    public async Task HandleLoadSegments(LoadPartitionSegmentsAction action, IDispatcher dispatcher)
    {
        var result = await client.GetPartitionSegmentsAsync(action.Topic, action.Partition).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadPartitionSegmentsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadPartitionSegmentsFailedAction(result.ErrorMessage ?? "Failed to load segments"));
    }

    [EffectMethod]
    public async Task HandleDeleteOldSegments(DeleteOldSegmentsAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteOldSegmentsAsync(action.Topic, action.Partition).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteOldSegmentsSuccessAction());
        else
            dispatcher.Dispatch(new DeleteOldSegmentsFailedAction(result.ErrorMessage ?? "Failed to delete segments"));
    }

    [EffectMethod]
    public async Task HandleSwitchProvider(SwitchStorageProviderAction action, IDispatcher dispatcher)
    {
        var result = await client.SwitchStorageProviderAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new SwitchStorageProviderSuccessAction());
        else
            dispatcher.Dispatch(new SwitchStorageProviderFailedAction(result.ErrorMessage ?? "Failed to switch provider"));
    }

    [EffectMethod]
    public async Task HandleStartMigration(StartStorageMigrationAction action, IDispatcher dispatcher)
    {
        var result = await client.StartStorageMigrationAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new StartStorageMigrationSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new StartStorageMigrationFailedAction(result.ErrorMessage ?? "Failed to start migration"));
    }

    [EffectMethod]
    public async Task HandleAbortMigration(AbortStorageMigrationAction action, IDispatcher dispatcher)
    {
        var result = await client.AbortStorageMigrationAsync(action.MigrationId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new AbortStorageMigrationSuccessAction());
        else
            dispatcher.Dispatch(new AbortStorageMigrationFailedAction(result.ErrorMessage ?? "Failed to abort migration"));
    }

    [EffectMethod(typeof(LoadBackupHistoryAction))]
    public async Task HandleLoadBackups(IDispatcher dispatcher)
    {
        var result = await client.GetBackupHistoryAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadBackupHistorySuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadBackupHistoryFailedAction(result.ErrorMessage ?? "Failed to load backups"));
    }

    [EffectMethod]
    public async Task HandleStartBackup(StartBackupAction action, IDispatcher dispatcher)
    {
        var result = await client.StartBackupAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new StartBackupSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new StartBackupFailedAction(result.ErrorMessage ?? "Failed to start backup"));
    }

    [EffectMethod]
    public async Task HandleRestoreBackup(RestoreBackupAction action, IDispatcher dispatcher)
    {
        var result = await client.RestoreBackupAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new RestoreBackupSuccessAction());
        else
            dispatcher.Dispatch(new RestoreBackupFailedAction(result.ErrorMessage ?? "Failed to restore backup"));
    }

    [EffectMethod]
    public async Task HandleDeleteBackup(DeleteBackupAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteBackupAsync(action.BackupId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteBackupSuccessAction(action.BackupId));
        else
            dispatcher.Dispatch(new DeleteBackupFailedAction(result.ErrorMessage ?? "Failed to delete backup"));
    }
}

