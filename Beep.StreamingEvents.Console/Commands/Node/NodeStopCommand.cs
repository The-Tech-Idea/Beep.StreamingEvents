using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Gracefully stop the streaming node")]
public sealed class NodeStopCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var node = PlatformHost.Services.GetRequiredService<IBeepStreamNode>();

        if (node.Status == NodeStatus.Stopped || node.Status == NodeStatus.Created)
        {
            AnsiConsole.MarkupLine("[yellow]Node is not running.[/]");
            return 0;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var linked  = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        var clean = true;
        await AnsiConsole.Status()
            .StartAsync("Draining and stopping node…", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Arc);
                try
                {
                    await node.StopAsync(linked.Token);
                }
                catch (OperationCanceledException)
                {
                    clean = false;
                    ctx.Status("[red]Timeout — forced stop[/]");
                }
            });

        AnsiConsole.Write(NodeStatusRenderer.BuildStopPanel(
            node.NodeId,
            clean ? "Clean shutdown" : "Forced (30 s timeout)"));

        return clean ? 0 : 1;
    }
}
