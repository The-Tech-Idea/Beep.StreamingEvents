using Beep.StreamingEvents.Web.Contracts.Services;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerReliabilityDashboardPageService
{
    Task<BeginnerReliabilityDashboardSnapshot> LoadSnapshotAsync();
}

public sealed class BeginnerReliabilityDashboardPageService(IStreamingAdminClient adminClient) : IBeginnerReliabilityDashboardPageService
{
    public async Task<BeginnerReliabilityDashboardSnapshot> LoadSnapshotAsync()
    {
        var dlqTask = adminClient.GetDlqEntriesAsync(page: 1, pageSize: 1);
        var sagaTask = adminClient.GetSagaInstancesAsync(page: 1, pageSize: 1);
        var outboxTask = adminClient.GetOutboxEntriesAsync(page: 1, pageSize: 1);
        var schemaTask = adminClient.GetSchemasAsync(page: 1, pageSize: 1);

        await Task.WhenAll(dlqTask, sagaTask, outboxTask, schemaTask).ConfigureAwait(false);

        var dlqResult = await dlqTask.ConfigureAwait(false);
        var sagaResult = await sagaTask.ConfigureAwait(false);
        var outboxResult = await outboxTask.ConfigureAwait(false);
        var schemaResult = await schemaTask.ConfigureAwait(false);

        return new BeginnerReliabilityDashboardSnapshot(
            DlqCount: dlqResult.IsSuccess && dlqResult.Value is not null ? (int)dlqResult.Value.TotalCount : 0,
            SagaCount: sagaResult.IsSuccess && sagaResult.Value is not null ? (int)sagaResult.Value.TotalCount : 0,
            OutboxPendingCount: outboxResult.IsSuccess && outboxResult.Value is not null ? (int)outboxResult.Value.TotalCount : 0,
            SchemaCount: schemaResult.IsSuccess && schemaResult.Value is not null ? (int)schemaResult.Value.TotalCount : 0);
    }
}

public sealed record BeginnerReliabilityDashboardSnapshot(
    int DlqCount,
    int SagaCount,
    int OutboxPendingCount,
    int SchemaCount);