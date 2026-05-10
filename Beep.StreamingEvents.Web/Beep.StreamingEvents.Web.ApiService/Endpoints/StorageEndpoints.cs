using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class StorageEndpoints
{
    public static IEndpointRouteBuilder MapStorageEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Storage).WithTags("Storage");

        group.MapGet("/providers", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetStorageProvidersAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetStorageProviders")
        .WithSummary("List storage providers");

        group.MapGet("/retention/metrics", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetRetentionMetricsAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetRetentionMetrics")
        .WithSummary("Get retention enforcement metrics");

        group.MapPost("/compact", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.TriggerCompactionAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Accepted() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("TriggerCompaction")
        .WithSummary("Trigger log compaction");

        group.MapGet("/partitions/{topic}/{partition:int}", async (
            string topic, int partition, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetPartitionSegmentsAsync(topic, partition, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetPartitionSegments")
        .WithSummary("Get segment files for a topic-partition");

        group.MapDelete("/partitions/{topic}/{partition:int}/old", async (
            string topic, int partition, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteOldSegmentsAsync(topic, partition, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteOldSegments")
        .WithSummary("Delete old segments for a topic-partition");

        group.MapPost("/switch", async (
            SwitchStorageProviderViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.SwitchStorageProviderAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Accepted() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SwitchStorageProvider")
        .WithSummary("Switch the active storage provider");

        group.MapPost("/migrate", async (
            StorageMigrationViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.StartStorageMigrationAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Accepted(value: result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("StartStorageMigration")
        .WithSummary("Start a live storage migration");

        group.MapDelete("/migrate/{migrationId}", async (
            string migrationId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AbortStorageMigrationAsync(migrationId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("AbortStorageMigration")
        .WithSummary("Abort a running storage migration");

        group.MapGet("/backups", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetBackupHistoryAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetBackupHistory")
        .WithSummary("List all backups");

        group.MapPost("/backups", async (
            BackupRequestViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.StartBackupAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Accepted(value: result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("StartBackup")
        .WithSummary("Start a new backup");

        group.MapPost("/backups/{backupId}/restore", async (
            string backupId, RestoreRequestViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var request = vm with { BackupId = backupId };
            var result = await service.RestoreBackupAsync(request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Accepted() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RestoreBackup")
        .WithSummary("Restore from a backup");

        group.MapDelete("/backups/{backupId}", async (
            string backupId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteBackupAsync(backupId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteBackup")
        .WithSummary("Delete a backup entry");

        // ── Tiered storage ────────────────────────────────────────────────────

        group.MapGet("/tiers/{topic}", async (
            string topic, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetTierDistributionAsync(topic, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTierDistribution")
        .WithSummary("Get tier distribution for a topic");

        group.MapGet("/tiers/status", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetTierMigrationStatusAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTierMigrationStatus")
        .WithSummary("Get tiered storage migration status");

        group.MapPost("/tiers/migrate", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.TriggerTierMigrationAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Accepted() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("TriggerTierMigration")
        .WithSummary("Trigger a manual tier migration cycle");

        return app;
    }
}

