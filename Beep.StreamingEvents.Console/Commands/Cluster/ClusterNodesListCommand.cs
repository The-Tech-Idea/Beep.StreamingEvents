using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

/// <summary>
/// Lists all nodes registered in the cluster with their role, status, partitions, and last heartbeat.
/// </summary>
internal sealed class ClusterNodesListCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        CancellationToken cancellationToken)
    {
        var cluster = PlatformHost.Services.GetService<IBeepStreamCluster>();
        if (cluster is null)
        {
            AnsiConsole.MarkupLine(
                "[red]Cluster not configured.[/] Use [bold]cluster init[/] first.");
            return 1;
        }

        await cluster.StartAsync(cancellationToken);

        var health       = cluster.GetHealth();
        var meta         = cluster.GetMetadata();
        var snapByNodeId = health.NodeSnapshots.ToDictionary(s => s.NodeId);

        var table = new Table()
            .Title("[bold cyan]Cluster Nodes[/]")
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Node ID[/]"))
            .AddColumn(new TableColumn("[bold]Role[/]"))
            .AddColumn(new TableColumn("[bold]Status[/]"))
            .AddColumn(new TableColumn("[bold]Partitions (leader)[/]"))
            .AddColumn(new TableColumn("[bold]Last Seen[/]"));

        foreach (var node in cluster.Nodes)
        {
            var role = meta.NodeRoles?.TryGetValue(node.NodeId, out var r) == true ? r : node.Role;
            snapByNodeId.TryGetValue(node.NodeId, out var snap);

            var statusMarkup = snap is not null
                ? ClusterTopologyRenderer.NodeStatusMarkup(snap.Status)
                : ClusterTopologyRenderer.NodeStatusMarkup(node.Status);

            var leaderPartitions = meta.Assignments
                .Where(a => string.Equals(a.LeaderNodeId, node.NodeId, StringComparison.OrdinalIgnoreCase))
                .GroupBy(a => a.Topic)
                .Select(g =>
                    $"{g.Key}({string.Join(",", g.Select(a => a.Partition))})")
                .ToList();

            var partitionsDisplay = leaderPartitions.Any()
                ? string.Join(" ", leaderPartitions)
                : "[dim]-[/]";

            var lastSeen = snap is not null
                ? snap.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                : "[dim]-[/]";

            var isController = string.Equals(
                meta.ControllerNodeId, node.NodeId, StringComparison.OrdinalIgnoreCase);
            var nodeIdDisplay = isController
                ? $"[bold]{Markup.Escape(node.NodeId)}[/] [yellow]★[/]"
                : Markup.Escape(node.NodeId);

            table.AddRow(
                nodeIdDisplay,
                role.ToString(),
                statusMarkup,
                partitionsDisplay,
                lastSeen);
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"  [dim]Total: {cluster.Nodes.Count} node(s)[/]");

        await cluster.DisposeAsync();
        return 0;
    }
}
