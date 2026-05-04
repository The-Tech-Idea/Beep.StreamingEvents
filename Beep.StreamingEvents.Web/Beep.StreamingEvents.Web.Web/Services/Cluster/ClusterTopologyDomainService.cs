using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Services.Cluster;

public sealed record PartitionPlacementRow(
    string TopicName,
    int PartitionId,
    string LeaderNodeId,
    IReadOnlyList<string> ReplicaNodeIds,
    IReadOnlyList<string> InSyncReplicaIds,
    long MessageCount)
{
    public bool IsUnderReplicated => ReplicaNodeIds.Count > InSyncReplicaIds.Count;
}

public sealed record TopologyAlert(Severity Severity, string Message);

public interface IClusterTopologyDomainService
{
    bool IsLoading { get; }
    string? Error { get; }
    string? TopologyWarning { get; }
    List<NodeSummaryDto> Nodes { get; }
    ClusterSummaryDto? Summary { get; }
    List<PartitionPlacementRow> PartitionRows { get; }
    List<TopologyAlert> Alerts { get; }

    Task LoadAsync(CancellationToken ct = default);

    // Node display helpers
    static string GetNodeCardStyle(string? status) =>
        $"cursor:pointer;border-left:4px solid {GetNodeBorderCss(status)}";

    static string GetNodeBorderCss(string? status) => status switch
    {
        "Running" or "RUNNING"   => "var(--mud-palette-success)",
        "Degraded" or "DEGRADED" => "var(--mud-palette-warning)",
        _                        => "var(--mud-palette-error)"
    };

    static Color GetRoleColor(string? role) => role switch
    {
        "ControllerBroker" => Color.Warning,
        "Broker"           => Color.Primary,
        _                  => Color.Info
    };

    static Color GetStatusColor(string? status) => status switch
    {
        "Running" or "RUNNING"   => Color.Success,
        "Degraded" or "DEGRADED" => Color.Warning,
        _                        => Color.Error
    };

    static string GetStatusIcon(string? status) => status switch
    {
        "Running" or "RUNNING"   => Icons.Material.Filled.CheckCircle,
        "Degraded" or "DEGRADED" => Icons.Material.Filled.Warning,
        _                        => Icons.Material.Filled.Error
    };

    // Partition assignment helpers
    int GetHostedPartitionCount(string nodeId);
    int GetLeaderPartitionCount(string nodeId);
    int GetReplicaPartitionCount(string nodeId);
    string? GetAssignmentLabel(PartitionPlacementRow row, string nodeId);
    Color GetAssignmentColor(PartitionPlacementRow row, string nodeId);
}

public sealed class ClusterTopologyDomainService : IClusterTopologyDomainService
{
    private readonly IStreamingAdminClient _adminClient;

    public bool IsLoading { get; private set; }
    public string? Error { get; private set; }
    public string? TopologyWarning { get; private set; }
    public List<NodeSummaryDto> Nodes { get; private set; } = [];
    public ClusterSummaryDto? Summary { get; private set; }
    public List<PartitionPlacementRow> PartitionRows { get; private set; } = [];
    public List<TopologyAlert> Alerts { get; private set; } = [];

    public ClusterTopologyDomainService(IStreamingAdminClient adminClient)
    {
        _adminClient = adminClient;
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsLoading       = true;
        Error           = null;
        TopologyWarning = null;
        Alerts          = [];

        try
        {
            var nodesTask   = _adminClient.GetNodesAsync(ct);
            var summaryTask = _adminClient.GetClusterSummaryAsync(ct);

            var nodesResult   = await nodesTask;
            var summaryResult = await summaryTask;

            var errors = new List<string>();

            if (nodesResult.IsSuccess && nodesResult.Value is not null)
                Nodes = nodesResult.Value.ToList();
            else
                errors.Add(nodesResult.ErrorMessage ?? "Failed to load nodes.");

            if (summaryResult.IsSuccess && summaryResult.Value is not null)
                Summary = summaryResult.Value;
            else
                errors.Add(summaryResult.ErrorMessage ?? "Failed to load cluster summary.");

            await LoadPartitionRowsAsync(ct);
            BuildAlerts();

            if (errors.Count > 0)
                Error = string.Join(" ", errors);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadPartitionRowsAsync(CancellationToken ct)
    {
        PartitionRows   = [];
        TopologyWarning = null;

        if ((Summary?.TopicCount ?? 0) <= 0)
            return;

        var topicsResult = await _adminClient.GetTopicsAsync(
            page: 1,
            pageSize: Math.Max(50, Summary?.TopicCount ?? 0),
            ct: ct);

        if (!topicsResult.IsSuccess || topicsResult.Value is null)
        {
            TopologyWarning = topicsResult.ErrorMessage ?? "Failed to load topics for partition placement.";
            return;
        }

        var topicNames = topicsResult.Value.Items
            .Select(topic => topic.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (topicNames.Length == 0)
            return;

        var detailResults = await Task.WhenAll(topicNames.Select(name => _adminClient.GetTopicDetailAsync(name, ct)));

        var rows = new List<PartitionPlacementRow>();
        foreach (var result in detailResults.Where(r => r.IsSuccess && r.Value is not null))
        {
            foreach (var partition in result.Value!.Partitions)
            {
                rows.Add(new PartitionPlacementRow(
                    TopicName:        result.Value.Name,
                    PartitionId:      partition.PartitionId,
                    LeaderNodeId:     partition.LeaderNodeId,
                    ReplicaNodeIds:   partition.ReplicaNodeIds,
                    InSyncReplicaIds: partition.InSyncReplicaIds,
                    MessageCount:     partition.MessageCount));
            }
        }

        if (rows.Count == 0)
            TopologyWarning = "Topic detail endpoints returned no partition placement data.";

        var failedTopics = detailResults.Count(r => !r.IsSuccess || r.Value is null);
        if (failedTopics > 0)
        {
            var msg = $"Detailed partition data could not be loaded for {failedTopics} topic(s).";
            TopologyWarning = string.IsNullOrWhiteSpace(TopologyWarning) ? msg : $"{TopologyWarning} {msg}";
        }

        PartitionRows = rows
            .OrderBy(r => r.TopicName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.PartitionId)
            .ToList();
    }

    private void BuildAlerts()
    {
        var alerts = new List<TopologyAlert>();

        var unavailableNodes = Nodes
            .Where(n => n.Status is not ("Running" or "RUNNING"))
            .Select(n => n.NodeId)
            .ToArray();

        if ((Summary?.OfflinePartitions ?? 0) > 0)
            alerts.Add(new TopologyAlert(Severity.Error,
                $"{Summary!.OfflinePartitions} partition(s) are offline. Inspect leader nodes and restart or reassign the affected replicas."));

        if ((Summary?.UnderReplicatedPartitions ?? 0) > 0)
            alerts.Add(new TopologyAlert(Severity.Warning,
                $"{Summary!.UnderReplicatedPartitions} partition(s) are under-replicated. Review broker capacity and replica health before publishing more load."));

        if (unavailableNodes.Length > 0)
            alerts.Add(new TopologyAlert(Severity.Warning,
                $"{unavailableNodes.Length} node(s) are not healthy: {string.Join(", ", unavailableNodes)}."));

        var underReplicatedExamples = PartitionRows
            .Where(r => r.IsUnderReplicated)
            .Take(3)
            .Select(r => $"{r.TopicName}[{r.PartitionId}]")
            .ToArray();

        if (underReplicatedExamples.Length > 0)
            alerts.Add(new TopologyAlert(Severity.Info,
                $"Review replica membership for {string.Join(", ", underReplicatedExamples)}" +
                $"{(((Summary?.UnderReplicatedPartitions ?? 0) > underReplicatedExamples.Length) ? " and other partitions." : ".")}"));

        if ((Summary?.TopicCount ?? 0) > 0 && PartitionRows.Count == 0)
            alerts.Add(new TopologyAlert(Severity.Info,
                "Topic placement is unavailable from the current runtime, so only node-level health is shown right now."));

        Alerts = alerts;
    }

    public int GetHostedPartitionCount(string nodeId)
        => PartitionRows.Count(r => IsReplicaNode(r, nodeId) ||
            string.Equals(r.LeaderNodeId, nodeId, StringComparison.OrdinalIgnoreCase));

    public int GetLeaderPartitionCount(string nodeId)
        => PartitionRows.Count(r => string.Equals(r.LeaderNodeId, nodeId, StringComparison.OrdinalIgnoreCase));

    public int GetReplicaPartitionCount(string nodeId)
        => PartitionRows.Count(r => IsReplicaNode(r, nodeId) &&
            !string.Equals(r.LeaderNodeId, nodeId, StringComparison.OrdinalIgnoreCase));

    public string? GetAssignmentLabel(PartitionPlacementRow row, string nodeId)
    {
        if (string.Equals(row.LeaderNodeId, nodeId, StringComparison.OrdinalIgnoreCase))
            return "Leader";

        if (!IsReplicaNode(row, nodeId))
            return null;

        return row.InSyncReplicaIds.Contains(nodeId, StringComparer.OrdinalIgnoreCase)
            ? "Replica"
            : "Lagging";
    }

    public Color GetAssignmentColor(PartitionPlacementRow row, string nodeId)
    {
        if (string.Equals(row.LeaderNodeId, nodeId, StringComparison.OrdinalIgnoreCase))
            return Color.Warning;

        return row.InSyncReplicaIds.Contains(nodeId, StringComparer.OrdinalIgnoreCase)
            ? Color.Success
            : Color.Error;
    }

    private static bool IsReplicaNode(PartitionPlacementRow row, string nodeId)
        => row.ReplicaNodeIds.Contains(nodeId, StringComparer.OrdinalIgnoreCase);
}
