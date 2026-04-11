using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

public sealed class StorageOperationsFacade : IStorageOperationsFacade
{
    private readonly StorageMigrationService _migrationService;
    private readonly StorageBackupService _backupService;
    private readonly StorageRestoreService _restoreService;

    public StorageOperationsFacade(
        StorageMigrationService migrationService,
        StorageBackupService backupService,
        StorageRestoreService restoreService)
    {
        _migrationService = migrationService ?? throw new ArgumentNullException(nameof(migrationService));
        _backupService = backupService ?? throw new ArgumentNullException(nameof(backupService));
        _restoreService = restoreService ?? throw new ArgumentNullException(nameof(restoreService));
    }

    public async Task<OperatorActionResult<StorageMigrationService.MigrationStats>> MigrateAsync(
        StorageMigrationRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        var validationIssues = ValidateMigrationRequest(request);
        if (validationIssues.Count > 0)
        {
            return OperatorActionResult<StorageMigrationService.MigrationStats>.ValidationFailed(
                "Storage migration request is invalid.",
                validationIssues.ToArray());
        }

        var bridge = progress is null
            ? null
            : new CallbackProgress<StorageMigrationService.MigrationProgress>(update =>
                progress.Report(new OperatorProgressUpdate(
                    Operation: "storage-migration",
                    Stage: update.Phase,
                    Message: BuildMigrationMessage(update),
                    StepIndex: update.TopicIndex,
                    StepCount: update.TotalTopics,
                    Percent: CalculatePercent(update.TopicIndex, update.TotalTopics))));

        try
        {
            var stats = await _migrationService.CopyAsync(
                source: request.Source,
                dest: request.Destination,
                topics: request.Topics,
                batchSize: request.BatchSize,
                verify: request.Verify,
                checkpointPath: request.CheckpointPath,
                progress: bridge,
                ct: ct).ConfigureAwait(false);

            var warnings = stats.Verified || !request.Verify
                ? Array.Empty<string>()
                : new[] { "Migration finished, but verification did not pass. Review offsets before switching traffic." };

            return OperatorActionResult<StorageMigrationService.MigrationStats>.Success(
                stats,
                $"Migrated {stats.MessagesCopied:N0} messages across {stats.TopicsCopied} topic(s).",
                warnings);
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<StorageMigrationService.MigrationStats>.Cancelled("Storage migration was cancelled.");
        }
        catch (FileNotFoundException ex)
        {
            return OperatorActionResult<StorageMigrationService.MigrationStats>.NotFound(
                "Storage migration could not find a required file.",
                ex.Message);
        }
        catch (NotSupportedException ex)
        {
            return OperatorActionResult<StorageMigrationService.MigrationStats>.Unsupported(
                "Storage migration is not supported by the selected provider configuration.",
                ex.Message);
        }
        catch (ArgumentException ex)
        {
            return OperatorActionResult<StorageMigrationService.MigrationStats>.ValidationFailed(
                "Storage migration request is invalid.",
                new OperatorValidationIssue("request", ex.Message));
        }
        catch (InvalidDataException ex)
        {
            return OperatorActionResult<StorageMigrationService.MigrationStats>.ValidationFailed(
                "Storage migration request is invalid.",
                new OperatorValidationIssue("request", ex.Message));
        }
        catch (Exception ex)
        {
            return OperatorActionResult<StorageMigrationService.MigrationStats>.Unexpected(
                "Storage migration failed.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<StorageBackupService.BackupStats>> BackupAsync(
        StorageBackupRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        var validationIssues = ValidateBackupRequest(request);
        if (validationIssues.Count > 0)
        {
            return OperatorActionResult<StorageBackupService.BackupStats>.ValidationFailed(
                "Storage backup request is invalid.",
                validationIssues.ToArray());
        }

        var bridge = progress is null
            ? null
            : new CallbackProgress<string>(message =>
                progress.Report(new OperatorProgressUpdate(
                    Operation: "storage-backup",
                    Stage: "export",
                    Message: message)));

        try
        {
            var stats = await _backupService.BackupAsync(
                request.Storage,
                request.OutputPath,
                bridge,
                ct).ConfigureAwait(false);

            return OperatorActionResult<StorageBackupService.BackupStats>.Success(
                stats,
                $"Created backup with {stats.MessageCount:N0} messages across {stats.TopicCount} topic(s).",
                warnings: Array.Empty<string>());
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<StorageBackupService.BackupStats>.Cancelled("Storage backup was cancelled.");
        }
        catch (DirectoryNotFoundException ex)
        {
            return OperatorActionResult<StorageBackupService.BackupStats>.NotFound(
                "Storage backup output path does not exist.",
                ex.Message);
        }
        catch (FileNotFoundException ex)
        {
            return OperatorActionResult<StorageBackupService.BackupStats>.NotFound(
                "Storage backup could not find a required file.",
                ex.Message);
        }
        catch (ArgumentException ex)
        {
            return OperatorActionResult<StorageBackupService.BackupStats>.ValidationFailed(
                "Storage backup request is invalid.",
                new OperatorValidationIssue("request", ex.Message));
        }
        catch (Exception ex)
        {
            return OperatorActionResult<StorageBackupService.BackupStats>.Unexpected(
                "Storage backup failed.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<StorageRestoreService.RestoreStats>> RestoreAsync(
        StorageRestoreRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        var validationIssues = ValidateRestoreRequest(request);
        if (validationIssues.Count > 0)
        {
            return OperatorActionResult<StorageRestoreService.RestoreStats>.ValidationFailed(
                "Storage restore request is invalid.",
                validationIssues.ToArray());
        }

        var bridge = progress is null
            ? null
            : new CallbackProgress<string>(message =>
                progress.Report(new OperatorProgressUpdate(
                    Operation: "storage-restore",
                    Stage: request.DryRun ? "preview" : "restore",
                    Message: message)));

        try
        {
            var stats = await _restoreService.RestoreAsync(
                storage: request.Storage,
                inputPath: request.InputPath,
                dryRun: request.DryRun,
                overwrite: request.Overwrite,
                onlyTopics: request.Topics,
                progress: bridge,
                ct: ct).ConfigureAwait(false);

            var summary = stats.DryRun
                ? $"Previewed restore of {stats.MessagesRestored:N0} messages across {stats.TopicsRestored} topic(s)."
                : $"Restored {stats.MessagesRestored:N0} messages across {stats.TopicsRestored} topic(s).";

            return OperatorActionResult<StorageRestoreService.RestoreStats>.Success(
                stats,
                summary,
                warnings: Array.Empty<string>());
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<StorageRestoreService.RestoreStats>.Cancelled("Storage restore was cancelled.");
        }
        catch (FileNotFoundException ex)
        {
            return OperatorActionResult<StorageRestoreService.RestoreStats>.NotFound(
                "Storage restore input file was not found.",
                ex.Message);
        }
        catch (DirectoryNotFoundException ex)
        {
            return OperatorActionResult<StorageRestoreService.RestoreStats>.NotFound(
                "Storage restore input path does not exist.",
                ex.Message);
        }
        catch (ArgumentException ex)
        {
            return OperatorActionResult<StorageRestoreService.RestoreStats>.ValidationFailed(
                "Storage restore request is invalid.",
                new OperatorValidationIssue("request", ex.Message));
        }
        catch (InvalidDataException ex)
        {
            return OperatorActionResult<StorageRestoreService.RestoreStats>.ValidationFailed(
                "Storage restore request is invalid.",
                new OperatorValidationIssue("request", ex.Message));
        }
        catch (Exception ex)
        {
            return OperatorActionResult<StorageRestoreService.RestoreStats>.Unexpected(
                "Storage restore failed.",
                ex.Message);
        }
    }

    private static List<OperatorValidationIssue> ValidateMigrationRequest(StorageMigrationRequest request)
    {
        var validationIssues = new List<OperatorValidationIssue>();

        if (request.Source is null)
            validationIssues.Add(new OperatorValidationIssue(nameof(request.Source), "Source provider is required."));

        if (request.Destination is null)
            validationIssues.Add(new OperatorValidationIssue(nameof(request.Destination), "Destination provider is required."));

        if (request.Source is not null && request.Destination is not null && ReferenceEquals(request.Source, request.Destination))
        {
            validationIssues.Add(new OperatorValidationIssue(
                nameof(request.Destination),
                "Destination provider must be a different instance from the source provider."));
        }

        if (request.BatchSize <= 0)
            validationIssues.Add(new OperatorValidationIssue(nameof(request.BatchSize), "Batch size must be greater than zero."));

        return validationIssues;
    }

    private static List<OperatorValidationIssue> ValidateBackupRequest(StorageBackupRequest request)
    {
        var validationIssues = new List<OperatorValidationIssue>();

        if (request.Storage is null)
            validationIssues.Add(new OperatorValidationIssue(nameof(request.Storage), "Storage provider is required."));

        if (string.IsNullOrWhiteSpace(request.OutputPath))
            validationIssues.Add(new OperatorValidationIssue(nameof(request.OutputPath), "Output path is required."));

        return validationIssues;
    }

    private static List<OperatorValidationIssue> ValidateRestoreRequest(StorageRestoreRequest request)
    {
        var validationIssues = new List<OperatorValidationIssue>();

        if (request.Storage is null)
            validationIssues.Add(new OperatorValidationIssue(nameof(request.Storage), "Storage provider is required."));

        if (string.IsNullOrWhiteSpace(request.InputPath))
            validationIssues.Add(new OperatorValidationIssue(nameof(request.InputPath), "Input path is required."));

        return validationIssues;
    }

    private static string BuildMigrationMessage(StorageMigrationService.MigrationProgress update)
    {
        if (string.IsNullOrWhiteSpace(update.CurrentTopic))
            return $"Processing migration step '{update.Phase}'.";

        return $"{update.CurrentTopic} ({update.TopicIndex}/{update.TotalTopics}) - {update.MessagesCopied:N0} messages copied.";
    }

    private static double? CalculatePercent(int current, int total)
    {
        if (total <= 0)
            return null;

        return Math.Clamp(current * 100.0 / total, 0, 100);
    }

    private sealed class CallbackProgress<T> : IProgress<T>
    {
        private readonly Action<T> _callback;

        public CallbackProgress(Action<T> callback)
        {
            _callback = callback ?? throw new ArgumentNullException(nameof(callback));
        }

        public void Report(T value)
            => _callback(value);
    }
}