using Spectre.Console;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Repl;

/// <summary>
/// Renders the startup welcome banner with node info, storage status and quick reference.
/// </summary>
internal static class WelcomeBanner
{
    private static readonly string[] _tips =
    {
        "Use `health --watch` for a live status board",
        "Try `topic list` to see all topics",
        "Run `storage status` to check the backend",
        "Use `produce <topic> <msg>` to publish messages",
        "Try `metrics show` for an engine metrics snapshot",
        "Use `run <file.beep>` to execute script files",
        "Tab completion works on commands and --flags",
        "History is saved across sessions (↑/↓ to navigate)",
        "Use `use tenant <id>` to scope commands to a tenant",
        "Try `time <command>` to measure execution speed",
        "Use `alias tl topic list` for short-cut commands",
        "Type `history 20` to review recent commands",
    };

    public static async Task RenderAsync()
    {
        var version = typeof(WelcomeBanner).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

        // Gather node info
        string nodeId      = "node-01";
        string role        = "ControllerBroker";
        string provider    = "inmemory";
        string statusDot   = "[green]●[/]";
        int    topicCount  = 0;

        try
        {
            var cfg     = PlatformHost.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
            var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();
            provider    = cfg["storage.provider"] ?? "inmemory";
            var topics  = await storage.ListTopicsAsync(default);
            topicCount  = topics.Count;
        }
        catch { statusDot = "[red]●[/]"; }

        var tip = _tips[DateTime.UtcNow.DayOfYear % _tips.Length];

        // Build banner panel
        var content = new Markup(
            $"  [bold cyan]Beep Streaming Platform[/]  v{version}\n" +
            $"  Node  : [aqua]{nodeId}[/]  {role}  {statusDot} Up\n" +
            $"  Store : [cyan]{provider}[/]  | Topics: {topicCount}\n" +
            $"  [dim]──────────────────────────────────────────[/]\n" +
            $"  [yellow]Tip:[/] [dim]{tip}[/]\n" +
            $"  [dim]──────────────────────────────────────────[/]\n" +
            $"  [dim]help  |  topic list  |  node status  |  health[/]\n" +
            $"  [dim]produce <topic> <msg>  |  storage status  |  exit[/]");

        var panel = new Panel(content)
            .Header("[bold]Welcome[/]")
            .Border(BoxBorder.Double)
            .Expand();

        AnsiConsole.Write(panel);
        AnsiConsole.MarkupLine("[grey]Type [white]help[/] for commands · Tab to complete · Ctrl-D / exit to quit[/]");
        AnsiConsole.WriteLine();
    }
}
