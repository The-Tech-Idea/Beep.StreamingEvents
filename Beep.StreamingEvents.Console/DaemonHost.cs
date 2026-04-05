using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Spectre.Console;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Runs beep-stream as a long-running daemon via <see cref="IHost"/>.
/// Started with: <c>beep-stream daemon</c> or as the default Docker CMD.
/// </summary>
public static class DaemonHost
{
    public static async Task<int> RunAsync(string[] args)
    {
        AnsiConsole.Write(new FigletText("beep-stream").Color(Color.Aqua));
        AnsiConsole.MarkupLine("[grey]Daemon mode — press Ctrl+C to stop[/]");

        try
        {
            var host = PlatformHost.Build(args);

            // Resolve the node early so any connection errors surface at startup.
            var node = host.Services.GetRequiredService<IBeepStreamNode>();
            var cfg  = host.Services.GetRequiredService<BeepStreamConfigFile>();
            var nodeId = cfg.GetString("node.id", Environment.MachineName);

            AnsiConsole.MarkupLine($"[green]Node [bold]{nodeId}[/] started[/]");

            await host.RunAsync();
            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.WriteException(ex);
            return 1;
        }
    }
}
