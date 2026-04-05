using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

internal sealed class ClusterInitSettings : CommandSettings
{
    [CommandOption("--cluster-id <id>")]
    [Description("Override generated cluster ID")]
    public string? ClusterId { get; init; }

    [CommandOption("--storage <provider>")]
    [Description("Storage provider hint (inmemory|sqlite|postgres|redis|sqlserver)")]
    public string? Storage { get; init; }

    [CommandOption("--node-id <id>")]
    [Description("Override node ID for the first controller node")]
    public string? NodeId { get; init; }
}

/// <summary>
/// Bootstraps the first ControllerBroker node and initialises cluster metadata.
/// </summary>
internal sealed class ClusterInitCommand : AsyncCommand<ClusterInitSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ClusterInitSettings settings,
        CancellationToken cancellationToken)
    {
        var clusterId = settings.ClusterId
                        ?? $"beep-cluster-{Guid.NewGuid().ToString("N")[..6]}";
        var nodeId    = settings.NodeId
                        ?? $"node-{Environment.MachineName.ToLowerInvariant()}";
        var storage   = settings.Storage ?? "inmemory";

        AnsiConsole.MarkupLine("[yellow]Initialising cluster...[/]");

        var cfg = new BeepStreamClusterConfig
        {
            ClusterId  = clusterId,
            MinNodes   = 1,
            InitialNodes = new[]
            {
                new BeepStreamNodeConfig
                {
                    NodeId = nodeId,
                    Role   = NodeRole.ControllerBroker
                }
            }
        };

        var cluster = BeepStreaming.CreateCluster(cfg);

        await AnsiConsole
            .Status()
            .StartAsync("Starting cluster...", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                await cluster.StartAsync(cancellationToken);
            });

        var meta = cluster.GetMetadata();

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Cluster [bold]{Markup.Escape(clusterId)}[/] initialised");

        var table = new Table()
            .Border(TableBorder.Rounded)
            .HideHeaders()
            .AddColumn("Key")
            .AddColumn("Value");

        table.AddRow("Controller", Markup.Escape(meta.ControllerNodeId ?? nodeId));
        table.AddRow("Epoch",      meta.MetadataVersion.ToString());
        table.AddRow("Storage",    Markup.Escape(storage));
        table.AddRow("Nodes",      cluster.Nodes.Count.ToString());

        AnsiConsole.Write(table);

        await cluster.DisposeAsync();
        return 0;
    }
}
