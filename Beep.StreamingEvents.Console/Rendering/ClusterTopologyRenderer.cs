using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class ClusterTopologyRenderer
{
    /// <summary>Renders a Spectre.Console Tree showing the full cluster topology.</summary>
    public static void Render(IBeepStreamCluster cluster)
    {
        var meta   = cluster.GetMetadata();
        var health = cluster.GetHealth();
        var snapByNodeId = health.NodeSnapshots.ToDictionary(s => s.NodeId);

        var root = new Tree(
            $"[bold cyan]Cluster:[/] [white]{Markup.Escape(cluster.ClusterId)}[/]  " +
            $"epoch [yellow]{meta.MetadataVersion}[/]  " +
            ClusterStatusMarkup(cluster.Status));

        foreach (var node in cluster.Nodes)
        {
            // Prefer metadata role (controller-elected) over node's own role
            var role = meta.NodeRoles?.TryGetValue(node.NodeId, out var r) == true ? r : node.Role;
            snapByNodeId.TryGetValue(node.NodeId, out var snap);

            var roleLabel = role switch
            {
                NodeRole.Controller       => "[bold magenta][CONTROLLER][/] ",
                NodeRole.ControllerBroker => "[bold magenta][CTRL+BROKER][/]",
                NodeRole.Broker           => "[bold blue][BROKER]    [/]    ",
                NodeRole.Observer         => "[dim][OBSERVER]  [/]    ",
                _                         => $"[grey][{role}][/]           "
            };

            var statusLabel = snap is not null
                ? NodeStatusMarkup(snap.Status)
                : NodeStatusMarkup(node.Status);

            var isController = (meta.ControllerNodeId ?? string.Empty)
                .Equals(node.NodeId, StringComparison.OrdinalIgnoreCase);
            var controllerStar = isController ? " [bold yellow]★ leader[/]" : string.Empty;

            var nodeLabel = $"{roleLabel} [white]{Markup.Escape(node.NodeId)}[/]  {statusLabel}{controllerStar}";
            var nodeTree  = root.AddNode(nodeLabel);

            // Health snapshot line
            if (snap is not null)
            {
                nodeTree.AddNode(
                    $"[dim]uptime {FormatUptime(snap.Uptime)}  " +
                    $"topics {snap.TopicCount}  " +
                    $"msgs↑ {snap.TotalMessagesIn}  msgs↓ {snap.TotalMessagesOut}[/]");

                if (!string.IsNullOrWhiteSpace(snap.ErrorMessage))
                    nodeTree.AddNode($"[red]Error: {Markup.Escape(snap.ErrorMessage)}[/]");
            }

            // Leader partitions
            var leaderAssignments = meta.Assignments
                .Where(a => string.Equals(a.LeaderNodeId, node.NodeId, StringComparison.OrdinalIgnoreCase))
                .GroupBy(a => a.Topic);

            foreach (var topicGroup in leaderAssignments)
            {
                var parts = string.Join(", ", topicGroup.Select(a => a.Partition));
                nodeTree.AddNode($"[green]{Markup.Escape(topicGroup.Key)}[/] [dim]leader→ partitions {parts}[/]");
            }

            // Replica partitions
            var replicaAssignments = meta.Assignments
                .Where(a => a.ReplicaNodeIds.Contains(node.NodeId) &&
                            !string.Equals(a.LeaderNodeId, node.NodeId, StringComparison.OrdinalIgnoreCase))
                .GroupBy(a => a.Topic);

            foreach (var topicGroup in replicaAssignments)
            {
                var parts = string.Join(", ", topicGroup.Select(a => a.Partition));
                nodeTree.AddNode($"[dim]{Markup.Escape(topicGroup.Key)} replica→ partitions {parts}[/]");
            }
        }

        AnsiConsole.Write(root);
    }

    // ── Internal helpers shared by command files ──────────────────────────────

    internal static string ClusterStatusMarkup(ClusterStatus status) => status switch
    {
        ClusterStatus.Running      => "[bold green]● Running[/]",
        ClusterStatus.Degraded     => "[bold yellow]⚠ Degraded[/]",
        ClusterStatus.Initializing => "[yellow]◌ Initializing[/]",
        ClusterStatus.Rebalancing  => "[yellow]↺ Rebalancing[/]",
        ClusterStatus.ShuttingDown => "[dim]↓ ShuttingDown[/]",
        ClusterStatus.Stopped      => "[dim]○ Stopped[/]",
        ClusterStatus.Offline      => "[grey]✕ Offline[/]",
        ClusterStatus.Error        => "[bold red]✗ Error[/]",
        _                          => $"[grey]{status}[/]"
    };

    internal static string NodeStatusMarkup(NodeStatus status) => status switch
    {
        NodeStatus.Running  => "[bold green]● Running[/]",
        NodeStatus.Starting => "[yellow]◌ Starting[/]",
        NodeStatus.Stopping => "[yellow]◌ Stopping[/]",
        NodeStatus.Stopped  => "[dim]○ Stopped[/]",
        NodeStatus.Faulted  => "[bold red]✕ Faulted[/]",
        NodeStatus.Suspect  => "[yellow]⚠ Suspect[/]",
        NodeStatus.Dead     => "[bold red]✗ Dead[/]",
        NodeStatus.Created  => "[dim]○ Created[/]",
        _                   => $"[grey]{status}[/]"
    };

    // ─────────────────────────────────────────────────────────────────────────

    private static string FormatUptime(TimeSpan uptime)
    {
        if (uptime.TotalDays >= 1)  return $"{(int)uptime.TotalDays}d {uptime.Hours}h";
        if (uptime.TotalHours >= 1) return $"{(int)uptime.TotalHours}h {uptime.Minutes}m";
        return $"{uptime.Minutes}m {uptime.Seconds}s";
    }
}
