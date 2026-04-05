using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

internal sealed class ClusterNodesAddSettings : CommandSettings
{
    [CommandArgument(0, "[address]")]
    [Description("Address of the new node (e.g. node-04:9090)")]
    public string? Address { get; init; }

    [CommandOption("--node-id <id>")]
    [Description("Explicit node ID (default: derived from address)")]
    public string? NodeId { get; init; }

    [CommandOption("--role <role>")]
    [Description("Role of the new node: Broker (default) or Observer")]
    public string? Role { get; init; }
}

/// <summary>
/// Registers a new broker node into the running cluster and triggers a partition rebalance.
/// </summary>
internal sealed class ClusterNodesAddCommand : AsyncCommand<ClusterNodesAddSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ClusterNodesAddSettings settings,
        CancellationToken cancellationToken)
    {
        var cluster = PlatformHost.Services.GetService<IBeepStreamCluster>();
        if (cluster is null)
        {
            AnsiConsole.MarkupLine(
                "[red]Cluster not configured.[/] Use [bold]cluster init[/] first.");
            return 1;
        }

        var address = settings.Address ?? "localhost:9090";
        var nodeId  = settings.NodeId
                      ?? address.Split(':')[0].ToLowerInvariant();
        var role    = Enum.TryParse<NodeRole>(settings.Role, ignoreCase: true, out var r)
                      ? r : NodeRole.Broker;

        await cluster.StartAsync(cancellationToken);

        IBeepStreamNode newNode = null!;

        await AnsiConsole
            .Status()
            .StartAsync($"Adding node [bold]{Markup.Escape(nodeId)}[/]...", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                newNode = await cluster.AddNodeAsync(
                    new BeepStreamNodeConfig
                    {
                        NodeId = nodeId,
                        Role   = role
                    },
                    cancellationToken);
            });

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Node [bold]{Markup.Escape(newNode.NodeId)}[/] added to cluster.");

        var table = new Table()
            .Border(TableBorder.Rounded)
            .HideHeaders()
            .AddColumn("Key")
            .AddColumn("Value");

        table.AddRow("Node ID",    Markup.Escape(newNode.NodeId));
        table.AddRow("Role",       role.ToString());
        table.AddRow("Address",    Markup.Escape(address));
        table.AddRow("Status",     newNode.Status.ToString());
        table.AddRow("Cluster",    Markup.Escape(cluster.ClusterId));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine("[dim]Partition rebalance triggered automatically.[/]");

        await cluster.DisposeAsync();
        return 0;
    }
}
