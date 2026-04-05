using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;

/// <summary>
/// beep-stream cg list
/// Lists all consumer groups known to the cluster, with their state and total lag.
/// </summary>
internal sealed class CgListCommand : AsyncCommand<CgListCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--page <n>")]
        [Description("Page number (default: 1).")]
        public int Page { get; init; } = 1;

        [CommandOption("--page-size <n>")]
        [Description("Items per page (default: 50).")]
        public int PageSize { get; init; } = 50;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var result = await admin.GetConsumerGroupsAsync(
            new PaginationRequest { Page = settings.Page, PageSize = settings.PageSize },
            cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var paged = result.Value!;
        if (paged.Items.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No consumer groups found.[/]");
            return 0;
        }

        AnsiConsole.MarkupLine($"[bold]Consumer Groups ({paged.TotalCount})[/]");
        AnsiConsole.Write(LagDashboardRenderer.BuildSummaryTable(paged.Items));

        if (paged.TotalPages > 1)
            AnsiConsole.MarkupLine($"[grey]Page {paged.Page}/{paged.TotalPages}[/]");

        return 0;
    }
}
