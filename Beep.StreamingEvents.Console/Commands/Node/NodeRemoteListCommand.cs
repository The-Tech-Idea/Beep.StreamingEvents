using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("List all remote streaming nodes registered in the local registry")]
internal sealed class NodeRemoteListCommand : AsyncCommand<NodeRemoteListCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--filter <role>")]
        [Description("Filter by role: Leader, Orphan, or Broker (default: all)")]
        public string? Filter { get; init; }
    }

    public override Task<int> ExecuteAsync(
        CommandContext context,
        Settings        settings,
        CancellationToken cancellationToken)
    {
        var registry = PlatformHost.Services.GetService<INodeRegistry>();

        if (registry is null)
        {
            AnsiConsole.MarkupLine(
                "[red]Node registry service is unavailable.[/] " +
                "Ensure the platform is started.");
            return Task.FromResult(1);
        }

        var nodes = settings.Filter?.ToLowerInvariant() switch
        {
            "leader"  => registry.GetLeaders(),
            "orphan"  => registry.GetOrphans(),
            _         => registry.GetAll(),
        };

        if (nodes.Count == 0)
        {
            AnsiConsole.MarkupLine(
                "[grey]No remote nodes registered.[/] " +
                "Use [bold]node connect <url>[/] to add one.");
            return Task.FromResult(0);
        }

        var table = new Table()
            .Title("Remote Nodes")
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Node ID[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]URL[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Role[/]").Centered())
            .AddColumn(new TableColumn("[bold]Status[/]").Centered())
            .AddColumn(new TableColumn("[bold]Leader[/]").Centered())
            .AddColumn(new TableColumn("[bold]Topics[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Uptime[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Label[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Last Probed[/]").RightAligned());

        foreach (var n in nodes)
        {
            var statusMarkup = n.IsOnline
                ? $"[green]{Markup.Escape(n.Status)}[/]"
                : $"[yellow]{Markup.Escape(n.Status)}[/]";

            var leaderMarkup = n.IsLeader ? "[green]Yes[/]" : "No";

            var lastProbed = n.LastProbed == System.DateTime.MinValue
                ? "[grey]Never[/]"
                : Markup.Escape(n.LastProbed.ToLocalTime().ToString("HH:mm:ss"));

            table.AddRow(
                Markup.Escape(n.NodeId),
                Markup.Escape(n.Url),
                Markup.Escape(n.Role),
                statusMarkup,
                leaderMarkup,
                n.TopicCount.ToString(),
                Markup.Escape(n.Uptime.ToString(@"d\.hh\:mm\:ss")),
                Markup.Escape(string.IsNullOrWhiteSpace(n.Label) ? n.NodeId : n.Label),
                lastProbed);
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]{nodes.Count} node(s) registered.[/]");
        return Task.FromResult(0);
    }
}
