using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

internal sealed class ClusterNodesRemoveSettings : CommandSettings
{
    [CommandArgument(0, "<nodeId>")]
    [Description("ID of the node to decommission")]
    public string NodeId { get; init; } = string.Empty;

    [CommandOption("--force")]
    [Description("Skip drain confirmation prompt")]
    public bool Force { get; init; }
}

/// <summary>
/// Marks a node as decommissioning, drains its partitions to remaining nodes,
/// then removes it from the cluster registry.
/// </summary>
internal sealed class ClusterNodesRemoveCommand : AsyncCommand<ClusterNodesRemoveSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ClusterNodesRemoveSettings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.NodeId))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] [bold]<nodeId>[/] argument is required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetService<IStreamingAdminService>();
        if (admin is null)
        {
            AnsiConsole.MarkupLine(
                "[red]Admin service is unavailable.[/]");
            return 1;
        }

        if (!settings.Force)
        {
            var confirm = AnsiConsole.Confirm(
                $"Decommission node [bold]{Markup.Escape(settings.NodeId)}[/] and drain its partitions?");
            if (!confirm)
            {
                AnsiConsole.MarkupLine("[dim]Cancelled.[/]");
                return 0;
            }
        }

        OperationResult<NodeAdminResult>? result = null;

        await AnsiConsole.Status()
            .StartAsync($"Decommissioning node [bold]{Markup.Escape(settings.NodeId)}[/]...", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                result = await admin.AdminDecommissionLiveNodeAsync(settings.NodeId, cancellationToken);
            });

        if (result is null || !result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] {Markup.Escape(result?.ErrorMessage ?? "Failed to decommission node.")}");
            return 1;
        }

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Node [bold]{Markup.Escape(settings.NodeId)}[/] decommissioned successfully.");
        return 0;
    }
}
