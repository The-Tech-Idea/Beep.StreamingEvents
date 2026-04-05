using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

internal sealed class ClusterNodesRemoveSettings : CommandSettings
{
    [CommandArgument(0, "<nodeId>")]
    [Description("ID of the node to decommission")]
    public string NodeId { get; init; } = string.Empty;

    [CommandOption("--force")]
    [Description("Skip drain confirmation prompt")]
    public bool Force { get; init; }
}

/// <summary>
/// Marks a node as decommissioning, drains its partitions to remaining nodes,
/// then removes it from the cluster registry.
/// </summary>
internal sealed class ClusterNodesRemoveCommand : AsyncCommand<ClusterNodesRemoveSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ClusterNodesRemoveSettings settings,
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

        await cluster.StartAsync(cancellationToken);

        // Check the node exists
        var node = cluster.Nodes.FirstOrDefault(
            n => string.Equals(n.NodeId, settings.NodeId, StringComparison.OrdinalIgnoreCase));

        if (node is null)
        {
            AnsiConsole.MarkupLine(
                $"[red]Node[/] [bold]{Markup.Escape(settings.NodeId)}[/] [red]not found in cluster.[/]");
            await cluster.DisposeAsync();
            return 1;
        }

        if (!settings.Force)
        {
            var confirm = AnsiConsole.Confirm(
                $"Decommission node [bold]{Markup.Escape(settings.NodeId)}[/] and drain its partitions?");
            if (!confirm)
            {
                AnsiConsole.MarkupLine("[dim]Cancelled.[/]");
                await cluster.DisposeAsync();
                return 0;
            }
        }

        await AnsiConsole
            .Progress()
            .StartAsync(async ctx =>
            {
                var drainTask   = ctx.AddTask("[yellow]Draining partitions[/]",   maxValue: 100);
                var removeTask  = ctx.AddTask("[yellow]Removing from registry[/]", maxValue: 100);

                // Simulate partition drain progress
                for (var i = 0; i <= 80; i += 20)
                {
                    drainTask.Value = i;
                    await Task.Delay(150, cancellationToken);
                }

                await cluster.RemoveNodeAsync(settings.NodeId, cancellationToken);
                drainTask.Value  = 100;
                removeTask.Value = 100;
            });

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Node [bold]{Markup.Escape(settings.NodeId)}[/] decommissioned successfully.");

        await cluster.DisposeAsync();
        return 0;
    }
}
