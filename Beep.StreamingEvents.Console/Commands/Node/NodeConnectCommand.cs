using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Connect to a remote streaming node and register it in the local registry")]
internal sealed class NodeConnectCommand : AsyncCommand<NodeConnectCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<url>")]
        [Description("Base URL of the remote node, e.g. http://node-leader:9091")]
        public string Url { get; init; } = string.Empty;

        [CommandOption("--name <label>")]
        [Description("Optional label for the node in the local registry")]
        public string? Label { get; init; }

        [CommandOption("--timeout <seconds>")]
        [Description("Probe timeout in seconds (default: 10)")]
        public int TimeoutSeconds { get; init; } = 10;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings        settings,
        CancellationToken cancellationToken)
    {
        var registry = PlatformHost.Services.GetService<INodeRegistry>();
        var client   = PlatformHost.Services.GetService<RemoteNodeClient>();

        if (registry is null || client is null)
        {
            AnsiConsole.MarkupLine(
                "[red]Node registry service is unavailable.[/] " +
                "Ensure the platform is started before connecting to remote nodes.");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(settings.Url))
        {
            AnsiConsole.MarkupLine("[red]URL is required.[/]");
            return 1;
        }

        RemoteNodeInfo? info = null;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(System.TimeSpan.FromSeconds(settings.TimeoutSeconds));

        await AnsiConsole.Status()
            .StartAsync($"Probing [bold]{Markup.Escape(settings.Url)}[/]…", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                info = await client.ProbeAsync(settings.Url, settings.Label, cts.Token);
            });

        if (info is null)
        {
            AnsiConsole.MarkupLine(
                $"[red]✗[/] Could not reach [bold]{Markup.Escape(settings.Url)}[/]. " +
                "Check the URL, firewall rules, and that the remote node admin server is running.");
            return 1;
        }

        registry.Register(info);

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Connected to [bold]{Markup.Escape(info.NodeId)}[/] and registered in local registry.");

        var table = new Table()
            .Border(TableBorder.Rounded)
            .HideHeaders()
            .AddColumn("Key")
            .AddColumn("Value");

        table.AddRow("Node ID",    Markup.Escape(info.NodeId));
        table.AddRow("URL",        Markup.Escape(info.Url));
        table.AddRow("Role",       Markup.Escape(info.Role));
        table.AddRow("Status",     Markup.Escape(info.Status));
        table.AddRow("Is Leader",  info.IsLeader ? "[green]Yes[/]" : "No");
        table.AddRow("Topics",     info.TopicCount.ToString());
        table.AddRow("Uptime",     Markup.Escape(info.Uptime.ToString(@"d\.hh\:mm\:ss")));
        table.AddRow("Version",    Markup.Escape(info.Version));
        table.AddRow("Label",      Markup.Escape(info.Label));

        AnsiConsole.Write(table);
        return 0;
    }
}
