using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

internal sealed class ClusterFailoverSettings : CommandSettings
{
    [CommandArgument(0, "<nodeId>")]
    [Description("ID of the node whose partitions should be forcibly re-elected")]
    public string NodeId { get; init; } = string.Empty;
}

/// <summary>
/// Forces a failover for a specific node, re-electing leaders for all partitions it owns.
/// </summary>
internal sealed class ClusterFailoverCommand : AsyncCommand<ClusterFailoverSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ClusterFailoverSettings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.NodeId))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] [bold]<nodeId>[/] argument is required.");
            return 1;
        }

        var cluster = PlatformHost.Services.GetService<IBeepStreamCluster>();
        if (cluster is null)
        {
            AnsiConsole.MarkupLine(
                "[red]Cluster not configured.[/] Use [bold]cluster init[/] first.");
            return 1;
        }

        await cluster.StartAsync(cancellationToken).ConfigureAwait(false);

        // Check node exists
        var node = cluster.Nodes.FirstOrDefault(
            n => string.Equals(n.NodeId, settings.NodeId, StringComparison.OrdinalIgnoreCase));

        if (node is null)
        {
            AnsiConsole.MarkupLine(
                $"[red]Node[/] [bold]{Markup.Escape(settings.NodeId)}[/] [red]not found in cluster.[/]");
            await cluster.DisposeAsync().ConfigureAwait(false);
            return 1;
        }

        // Capture affected partitions before failover
        var meta = cluster.GetMetadata();
        var affectedPartitions = meta.Assignments
            .Where(a => string.Equals(a.LeaderNodeId, settings.NodeId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        AnsiConsole.MarkupLine(
            $"[yellow]Forcing failover[/] for node [bold]{Markup.Escape(settings.NodeId)}[/] " +
            $"({affectedPartitions.Count} partition(s) affected)");

        await AnsiConsole
            .Status()
            .StartAsync("Triggering failover...", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                // HandleNodeFailureAsync is on the concrete BeepStreamingCluster class.
                if (cluster is BeepStreamingCluster concreteCluster)
                {
                    await concreteCluster.HandleNodeFailureAsync(settings.NodeId, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    // Fallback: remove and let the cluster's auto-failover handle it.
                    await cluster.RemoveNodeAsync(settings.NodeId, cancellationToken).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Failover complete for node [bold]{Markup.Escape(settings.NodeId)}[/].");

        if (affectedPartitions.Any())
        {
            AnsiConsole.MarkupLine("  Re-elected partition leadership:");
            foreach (var group in affectedPartitions.GroupBy(a => a.Topic))
            {
                var parts = string.Join(", ", group.Select(a => a.Partition));
                AnsiConsole.MarkupLine(
                    $"    [green]{Markup.Escape(group.Key)}[/] partitions {parts}");
            }
        }

        await cluster.DisposeAsync().ConfigureAwait(false);
        return 0;
    }
}
