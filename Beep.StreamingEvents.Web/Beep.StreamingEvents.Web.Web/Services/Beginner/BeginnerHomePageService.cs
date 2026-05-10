using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerHomePageService
{
    Task<BeginnerHomeLoadResult> LoadSnapshotAsync();
}

public sealed class BeginnerHomePageService(IStreamingAdminClient adminClient) : IBeginnerHomePageService
{
    public async Task<BeginnerHomeLoadResult> LoadSnapshotAsync()
    {
        var clusterTask = adminClient.GetClusterSummaryAsync();
        var nodesTask = adminClient.GetNodesAsync();
        var remoteClustersTask = adminClient.ListRemoteClustersAsync();
        var topicTask = adminClient.GetTopicsAsync(page: 1, pageSize: 1);
        var consumerTask = adminClient.GetConsumerGroupsAsync(page: 1, pageSize: 1);
        var dlqTask = adminClient.GetDlqEntriesAsync(page: 1, pageSize: 1);

        await Task.WhenAll(clusterTask, nodesTask, remoteClustersTask, topicTask, consumerTask, dlqTask).ConfigureAwait(false);

        var clusterResult = await clusterTask.ConfigureAwait(false);
        var nodesResult = await nodesTask.ConfigureAwait(false);
        var remoteClustersResult = await remoteClustersTask.ConfigureAwait(false);
        var topicResult = await topicTask.ConfigureAwait(false);
        var consumerResult = await consumerTask.ConfigureAwait(false);
        var dlqResult = await dlqTask.ConfigureAwait(false);

        var currentNodes = nodesResult.IsSuccess && nodesResult.Value is not null ? nodesResult.Value : [];
        var currentNodeCount = currentNodes.Count;
        var healthyNodeCount = currentNodes.Count(node => string.Equals(node.Status, "Running", StringComparison.OrdinalIgnoreCase));
        var topicCount = topicResult.IsSuccess && topicResult.Value is not null ? (int)topicResult.Value.TotalCount : 0;
        var consumerCount = consumerResult.IsSuccess && consumerResult.Value is not null ? (int)consumerResult.Value.TotalCount : 0;
        var dlqCount = dlqResult.IsSuccess && dlqResult.Value is not null ? (int)dlqResult.Value.TotalCount : 0;

        var snapshot = new BeginnerHomeSnapshot(
            clusterResult.IsSuccess ? clusterResult.Value : null,
            remoteClustersResult.IsSuccess && remoteClustersResult.Value is not null ? remoteClustersResult.Value : [],
            currentNodeCount,
            healthyNodeCount,
            topicCount,
            consumerCount,
            dlqCount);

        var loadFailed = !clusterResult.IsSuccess
            || (!topicResult.IsSuccess && !consumerResult.IsSuccess && !dlqResult.IsSuccess);

        var errorMessage = clusterResult.ErrorMessage
            ?? topicResult.ErrorMessage
            ?? consumerResult.ErrorMessage
            ?? dlqResult.ErrorMessage;

        return new BeginnerHomeLoadResult(snapshot, loadFailed, errorMessage);
    }
}

public sealed record BeginnerHomeSnapshot(
    ClusterSummaryDto? CurrentCluster,
    IReadOnlyList<RemoteClusterDto> RemoteClusters,
    int CurrentNodeCount,
    int HealthyNodeCount,
    int TopicCount,
    int ConsumerCount,
    int DlqCount);

public sealed record BeginnerHomeLoadResult(
    BeginnerHomeSnapshot Snapshot,
    bool LoadFailed,
    string? ErrorMessage);