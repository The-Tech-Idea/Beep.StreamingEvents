using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Start the streaming node")]
public sealed class NodeStartCommand : AsyncCommand<NodeStartCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--blocking")]
        [Description("Block until Ctrl-C / SIGTERM after start")]
        public bool Blocking { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var node     = PlatformHost.Services.GetRequiredService<IBeepStreamNode>();
        var cfg      = PlatformHost.Services.GetRequiredService<BeepStreamConfigFile>();
        var provider = cfg.GetString("storage.provider", "inmemory");

        if (node.Status == NodeStatus.Running)
        {
            AnsiConsole.MarkupLine("[yellow]Node is already running.[/]");
            return 0;
        }

        await AnsiConsole.Status()
            .StartAsync("Starting node…", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                await node.StartAsync(CancellationToken.None);
            });

        AnsiConsole.Write(NodeStatusRenderer.BuildStartPanel(node, provider));

        if (settings.Blocking)
        {
            AnsiConsole.MarkupLine("[grey]Press [bold]Ctrl-C[/] to stop.[/]");
            using var cts = new CancellationTokenSource();
            System.Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            try { await Task.Delay(Timeout.Infinite, cts.Token); } catch (OperationCanceledException) { }
            await node.StopAsync(CancellationToken.None);
            AnsiConsole.Write(NodeStatusRenderer.BuildStopPanel(node.NodeId));
        }

        return 0;
    }
}
