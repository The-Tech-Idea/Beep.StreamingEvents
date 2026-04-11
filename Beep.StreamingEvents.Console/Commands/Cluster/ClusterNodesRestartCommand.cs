using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Cluster;

internal sealed class ClusterNodesRestartSettings : CommandSettings
{
    [CommandArgument(0, "<nodeId>")]
    [Description("ID of the node to restart gracefully")]
    public string NodeId { get; init; } = string.Empty;

    [CommandOption("--force")]
    [Description("Skip restart confirmation prompt")]
    public bool Force { get; init; }
}

/// <summary>
/// Gracefully restarts a live node while preserving the same node ID and forcing a higher incarnation.
/// </summary>
internal sealed class ClusterNodesRestartCommand : AsyncCommand<ClusterNodesRestartSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ClusterNodesRestartSettings settings,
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
            AnsiConsole.MarkupLine("[red]Admin service is unavailable.[/]");
            return 1;
        }

        if (!settings.Force)
        {
            var confirm = AnsiConsole.Confirm(
                $"Gracefully restart node [bold]{Markup.Escape(settings.NodeId)}[/] and assign it a new incarnation?");
            if (!confirm)
            {
                AnsiConsole.MarkupLine("[dim]Cancelled.[/]");
                return 0;
            }
        }

        OperationResult<NodeAdminResult>? result = null;

        await AnsiConsole.Status()
            .StartAsync($"Restarting node [bold]{Markup.Escape(settings.NodeId)}[/]...", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                result = await admin.AdminRestartLiveNodeAsync(settings.NodeId, cancellationToken);
            });

        if (result is null || !result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]✗[/] {Markup.Escape(result?.ErrorMessage ?? "Failed to restart node.")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓[/] Node [bold]{Markup.Escape(settings.NodeId)}[/] restarted gracefully.");
        return 0;
    }
}