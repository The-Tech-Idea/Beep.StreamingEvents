using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

/// <summary>
/// Renders an ASCII topology tree of the cluster using a Spectre.Console Tree widget.
/// </summary>
internal sealed class ClusterTopologyCommand : AsyncCommand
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

        ClusterTopologyRenderer.Render(cluster);

        await cluster.DisposeAsync();
        return 0;
    }
}
