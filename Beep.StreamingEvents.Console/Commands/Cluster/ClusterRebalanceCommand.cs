using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

/// <summary>
/// Triggers a partition rebalance across all running nodes and shows a before/after diff.
/// </summary>
internal sealed class ClusterRebalanceCommand : AsyncCommand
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

        // Snapshot BEFORE
        var before = cluster.GetMetadata();
        var beforeSummary = BuildAssignmentSummary(before, cluster.Nodes);

        AnsiConsole.MarkupLine("[yellow]Rebalancing partitions...[/]");

        await AnsiConsole
            .Status()
            .StartAsync("Rebalancing...", async ctx =>
            {
                ctx.Spinner(Spinner.Known.BouncingBar);
                await cluster.RebalanceAsync(cancellationToken);
            });

        // Snapshot AFTER
        var after = cluster.GetMetadata();
        var afterSummary = BuildAssignmentSummary(after, cluster.Nodes);

        // Render diff
        var table = new Table()
            .Title("[bold cyan]Partition Rebalance Result[/]")
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Node[/]"))
            .AddColumn(new TableColumn("[bold]Before[/]"))
            .AddColumn(new TableColumn("[bold]After[/]"));

        var allNodes = beforeSummary.Keys.Union(afterSummary.Keys)
            .Distinct()
            .OrderBy(n => n);

        foreach (var nodeId in allNodes)
        {
            beforeSummary.TryGetValue(nodeId, out var b);
            afterSummary.TryGetValue(nodeId, out var a);

            var beforeMarkup = b ?? "[dim]-[/]";
            var afterMarkup  = a ?? "[dim]-[/]";
            var changed = !string.Equals(b, a, StringComparison.Ordinal);

            table.AddRow(
                changed ? $"[yellow]{Markup.Escape(nodeId)}[/]" : Markup.Escape(nodeId),
                beforeMarkup,
                changed ? $"[bold]{afterMarkup}[/]" : afterMarkup);
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine("[green]✓[/] Rebalance complete.");

        await cluster.DisposeAsync();
        return 0;
    }

    // ─────────────────────────────────────────────────────────────────────────

    private static Dictionary<string, string> BuildAssignmentSummary(
        ClusterMetadata meta,
        IReadOnlyList<IBeepStreamNode> nodes)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in nodes)
        {
            var groups = meta.Assignments
                .Where(a => string.Equals(a.LeaderNodeId, node.NodeId, StringComparison.OrdinalIgnoreCase))
                .GroupBy(a => a.Topic)
                .Select(g => $"{g.Key}({string.Join(",", g.Select(a => a.Partition))})")
                .ToList();

            result[node.NodeId] = groups.Any()
                ? string.Join("  ", groups)
                : "(no partitions)";
        }

        return result;
    }
}
