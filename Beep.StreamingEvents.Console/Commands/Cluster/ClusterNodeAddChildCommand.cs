using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

internal sealed class ClusterNodeAddChildSettings : CommandSettings
{
    [CommandOption("--leader <url>")]
    [Description("Base URL of the leader node that will accept the orphan, e.g. http://node-leader:9091")]
    public string? LeaderUrl { get; init; }

    [CommandOption("--node-id <id>")]
    [Description("Node ID of the orphan to register with the leader")]
    public string? NodeId { get; init; }

    [CommandOption("--role <role>")]
    [Description("Role to assign to the orphan node: Broker (default) or Observer")]
    public string? Role { get; init; }

    [CommandOption("--orphan-url <url>")]
    [Description("Base URL of the orphan node so the leader can reach it later (optional)")]
    public string? OrphanUrl { get; init; }
}

/// <summary>
/// Asks a remote leader node to register an orphan (follower) node.
/// The leader must be reachable via its admin HTTP server.
/// </summary>
[Description("Request a remote leader node to register an orphan node as a member")]
internal sealed class ClusterNodeAddChildCommand : AsyncCommand<ClusterNodeAddChildSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext            context,
        ClusterNodeAddChildSettings settings,
        CancellationToken         cancellationToken)
    {
        var client   = PlatformHost.Services.GetService<RemoteNodeClient>();
        var registry = PlatformHost.Services.GetService<INodeRegistry>();

        if (client is null)
        {
            AnsiConsole.MarkupLine(
                "[red]RemoteNodeClient service is unavailable.[/] " +
                "Ensure the platform is started.");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(settings.LeaderUrl))
        {
            AnsiConsole.MarkupLine("[red]--leader <url> is required.[/]");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(settings.NodeId))
        {
            AnsiConsole.MarkupLine("[red]--node-id <id> is required.[/]");
            return 1;
        }

        var role      = string.IsNullOrWhiteSpace(settings.Role) ? "Broker" : settings.Role;
        var orphanUrl = settings.OrphanUrl ?? string.Empty;

        NodeJoinAcceptance? acceptance = null;

        await AnsiConsole.Status()
            .StartAsync(
                $"Requesting leader [bold]{Markup.Escape(settings.LeaderUrl)}[/] to accept orphan [bold]{Markup.Escape(settings.NodeId)}[/]…",
                async ctx =>
                {
                    ctx.Spinner(Spinner.Known.Dots);
                    acceptance = await client.RequestAddOrphanWithAcceptanceAsync(
                        settings.LeaderUrl,
                        settings.NodeId,
                        role,
                        orphanUrl,
                        null,
                        cancellationToken);
                });

        if (acceptance is null || !acceptance.Accepted)
        {
            AnsiConsole.MarkupLine(
                $"[red]✗[/] Leader at [bold]{Markup.Escape(settings.LeaderUrl)}[/] rejected or could not be reached. " +
                $"Check that the leader is running and the URL is correct. {Markup.Escape(acceptance?.Error ?? string.Empty)}");
            return 1;
        }

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Leader accepted orphan [bold]{Markup.Escape(settings.NodeId)}[/].");

        // If the leader was already in our local registry, update its topology record
        if (registry is not null)
        {
            var leader = registry.GetAll()
                .FirstOrDefault(n => string.Equals(n.Url, settings.LeaderUrl.TrimEnd('/'),
                           System.StringComparison.OrdinalIgnoreCase));

            // Register the orphan in local registry so remote-list reflects the new state
            registry.Register(new RemoteNodeInfo
            {
                NodeId = acceptance.NodeId,
                ClusterId = acceptance.ClusterId,
                Url = orphanUrl,
                Role = acceptance.Role,
                Status = string.Equals(acceptance.MembershipState, NodeMembershipState.Active.ToString(), System.StringComparison.OrdinalIgnoreCase)
                    ? NodeStatus.Running.ToString()
                    : NodeStatus.Starting.ToString(),
                MembershipState = acceptance.MembershipState,
                Incarnation = acceptance.Incarnation,
                LeaderUrl = acceptance.LeaderUrl ?? settings.LeaderUrl.TrimEnd('/'),
                Label = acceptance.NodeId,
            });
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .HideHeaders()
            .AddColumn("Key")
            .AddColumn("Value");

        table.AddRow("Orphan Node ID", Markup.Escape(settings.NodeId));
        table.AddRow("Role",           Markup.Escape(acceptance.Role));
        table.AddRow("Cluster",        Markup.Escape(acceptance.ClusterId ?? "(unknown)"));
        table.AddRow("Membership",     Markup.Escape(acceptance.MembershipState));
        table.AddRow("Incarnation",    Markup.Escape(acceptance.Incarnation.ToString()));
        table.AddRow("Leader URL",     Markup.Escape(acceptance.LeaderUrl ?? settings.LeaderUrl));
        if (!string.IsNullOrWhiteSpace(orphanUrl))
            table.AddRow("Orphan URL", Markup.Escape(orphanUrl));
        table.AddRow("Result",         "[green]Accepted[/]");

        AnsiConsole.Write(table);
        return 0;
    }
}
