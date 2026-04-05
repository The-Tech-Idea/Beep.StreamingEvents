using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Outbox;

/// <summary>
/// beep-stream outbox pending [--limit &lt;n&gt;]
/// Lists pending (unprocessed) outbox records.
/// </summary>
internal sealed class OutboxPendingCommand : AsyncCommand<OutboxPendingCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--limit <n>")]
        [Description("Maximum number of pending records to show (default: 50).")]
        public int Limit { get; init; } = 50;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var result = await admin.GetOutboxEntriesAsync(
            new PaginationRequest { Page = 1, PageSize = Math.Max(1, settings.Limit) },
            cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var paged = result.Value!;

        if (paged.Items.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]✔ No pending outbox entries.[/]");
            return 0;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]Pending Outbox Entries ({paged.Items.Count})[/]")
            .AddColumn(new TableColumn("[bold]Entry ID[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Topic[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Status[/]").Centered())
            .AddColumn(new TableColumn("[bold]Retries[/]").Centered())
            .AddColumn(new TableColumn("[bold]Queued At[/]").Centered())
            .AddColumn(new TableColumn("[bold]Key[/]").LeftAligned());

        foreach (var entry in paged.Items)
        {
            var idShort = entry.EntryId.Length > 16 ? entry.EntryId[..16] + "…" : entry.EntryId;
            var statusMarkup = entry.Status.ToUpperInvariant() switch
            {
                "DISPATCHED" => "[bold green]Dispatched[/]",
                "FAILED"     => "[bold red]Failed[/]",
                "PENDING"    => "[yellow]Pending[/]",
                _            => Markup.Escape(entry.Status)
            };

            table.AddRow(
                Markup.Escape(idShort),
                Markup.Escape(entry.Topic),
                statusMarkup,
                entry.RetryCount.ToString(),
                entry.QueuedAt.ToString("MM-dd HH:mm:ss"),
                Markup.Escape(entry.Key ?? "—"));
        }

        AnsiConsole.Write(table);

        if (paged.TotalCount > settings.Limit)
            AnsiConsole.MarkupLine($"[grey](showing top {settings.Limit} of {paged.TotalCount} — use --limit to increase)[/]");

        return 0;
    }
}
