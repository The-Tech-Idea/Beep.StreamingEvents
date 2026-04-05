using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

/// <summary>
/// Shows a high-level cluster summary: status, node health counts, and topic count.
/// </summary>
internal sealed class ClusterStatusCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        CancellationToken cancellationToken)
    {
        var cluster = PlatformHost.Services.GetService<IBeepStreamCluster>();
        if (cluster is null)
        {
            AnsiConsole.MarkupLine(
                "[red]Cluster not configured.[/] Use [bold]cluster init[/] to bootstrap a cluster first.");
            return 1;
        }

        await cluster.StartAsync(cancellationToken);

        var health  = cluster.GetHealth();
        var meta    = cluster.GetMetadata();
        var storage = PlatformHost.Services.GetService<IStreamStorageProvider>();

        var topicCount = 0;
        if (storage is not null)
        {
            var topics = await storage.ListTopicsAsync(cancellationToken);
            topicCount = topics.Count;
        }

        var lines = new List<string>
        {
            $"Cluster: [bold]{Markup.Escape(cluster.ClusterId)}[/]  " +
            $"Epoch: [yellow]{meta.MetadataVersion}[/]  " +
            $"Nodes: [cyan]{health.TotalNodes}[/]  " +
            $"Topics: [cyan]{topicCount}[/]",
            string.Empty,
            $"  {ClusterTopologyRenderer.ClusterStatusMarkup(cluster.Status)}" +
            $"  {health.HealthyNodes}/{health.TotalNodes} nodes healthy"
        };

        if (health.FaultedNodes > 0)
            lines.Add($"  [yellow]⚠[/]  {health.FaultedNodes} node(s) faulted");

        if (meta.ControllerNodeId is not null)
            lines.Add($"  Leader: [bold]{Markup.Escape(meta.ControllerNodeId)}[/]");

        var panel = new Panel(string.Join("\n", lines))
        {
            Header  = new PanelHeader("[bold cyan] Cluster Status [/]"),
            Border  = BoxBorder.Rounded,
            Padding = new Padding(1, 0)
        };

        AnsiConsole.Write(panel);

        await cluster.DisposeAsync();
        return 0;
    }
}
