using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

/// <summary>
/// Shows the current cluster leader (controller) node, epoch, and since-when it holds leadership.
/// </summary>
internal sealed class ClusterLeaderCommand : AsyncCommand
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

        var meta = cluster.GetMetadata();

        if (meta.ControllerNodeId is null)
        {
            AnsiConsole.MarkupLine("[yellow]No active leader.[/] The cluster may still be electing.");
            await cluster.DisposeAsync();
            return 0;
        }

        // Find leader node details
        var leaderNode = cluster.Nodes.FirstOrDefault(
            n => string.Equals(n.NodeId, meta.ControllerNodeId, StringComparison.OrdinalIgnoreCase));

        var statusMarkup = leaderNode is not null
            ? ClusterTopologyRenderer.NodeStatusMarkup(leaderNode.Status)
            : "[dim]unknown[/]";

        var table = new Table()
            .Title("[bold cyan]Cluster Leader[/]")
            .Border(TableBorder.Rounded)
            .HideHeaders()
            .AddColumn("Key")
            .AddColumn("Value");

        table.AddRow("Leader",  $"[bold]{Markup.Escape(meta.ControllerNodeId)}[/]");
        table.AddRow("Epoch",   meta.MetadataVersion.ToString());
        table.AddRow("Status",  statusMarkup);
        table.AddRow("Cluster", Markup.Escape(cluster.ClusterId));
        table.AddRow("As of",   meta.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss UTC"));

        AnsiConsole.Write(table);

        await cluster.DisposeAsync();
        return 0;
    }
}
