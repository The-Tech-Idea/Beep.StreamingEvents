using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// <c>beep-stream node status</c> — prints a summary table of the running node.
/// Delegates rendering to <see cref="NodeStatusRenderer"/>.
/// </summary>
[Description("Show node status")]
public sealed class NodeStatusCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var node     = PlatformHost.Services.GetRequiredService<IBeepStreamNode>();
        var cfg      = PlatformHost.Services.GetRequiredService<BeepStreamConfigFile>();
        var provider = cfg.GetString("storage.provider", "inmemory");

        AnsiConsole.Write(NodeStatusRenderer.BuildStatusTable(node, provider));
        AnsiConsole.Write(NodeStatusRenderer.BuildProcessTable());

        await Task.CompletedTask;
        return 0;
    }
}
