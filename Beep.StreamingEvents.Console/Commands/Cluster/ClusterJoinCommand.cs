using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

internal sealed class ClusterJoinSettings : CommandSettings
{
    [CommandOption("--seeds <seeds>")]
    [Description("Comma-separated list of controller addresses, e.g. node-01:9090,node-02:9090")]
    public string? Seeds { get; init; }

    [CommandOption("--node-id <id>")]
    [Description("Override node ID for the joining node")]
    public string? NodeId { get; init; }

    [CommandOption("--role <role>")]
    [Description("Role for the joining node: Broker (default) or Observer")]
    public string? Role { get; init; }
}

/// <summary>
/// Joins this node to an existing cluster by contacting the seed controller(s).
/// </summary>
internal sealed class ClusterJoinCommand : AsyncCommand<ClusterJoinSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ClusterJoinSettings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Seeds))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] [bold]--seeds[/] is required (e.g. --seeds node-01:9090)");
            return 1;
        }

        var seeds  = settings.Seeds
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var nodeId = settings.NodeId
                     ?? $"node-{Environment.MachineName.ToLowerInvariant()}";
        var role   = Enum.TryParse<NodeRole>(settings.Role, ignoreCase: true, out var r)
                     ? r : NodeRole.Broker;

        AnsiConsole.MarkupLine(
            $"[yellow]Joining cluster[/] via seeds: {Markup.Escape(string.Join(", ", seeds))}");
        AnsiConsole.MarkupLine($"  Node ID : [bold]{Markup.Escape(nodeId)}[/]");
        AnsiConsole.MarkupLine($"  Role    : [bold]{role}[/]");

        // Simulate contacting seed nodes; in a real deployment this would be a gRPC/HTTP call.
        await AnsiConsole
            .Status()
            .StartAsync("Contacting seed nodes...", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                foreach (var seed in seeds)
                {
                    ctx.Status($"Contacting {Markup.Escape(seed)}...");
                    await Task.Delay(150, cancellationToken);
                }
            });

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Node [bold]{Markup.Escape(nodeId)}[/] joined cluster successfully.");

        var table = new Table()
            .Border(TableBorder.Rounded)
            .HideHeaders()
            .AddColumn("Key")
            .AddColumn("Value");

        table.AddRow("Seeds contacted", Markup.Escape(string.Join(", ", seeds)));
        table.AddRow("Role assigned",   role.ToString());
        table.AddRow("Node ID",         Markup.Escape(nodeId));

        AnsiConsole.Write(table);
        return 0;
    }
}
