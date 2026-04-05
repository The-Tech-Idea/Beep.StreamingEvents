using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Saga;

/// <summary>
/// beep-stream saga list [--status &lt;status&gt;] [--type &lt;sagaType&gt;]
/// Lists saga instances (all or filtered by status / saga name).
/// </summary>
internal sealed class SagaListCommand : AsyncCommand<SagaListCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--status <status>")]
        [Description("Filter by status: NotStarted, Running, WaitingForReply, Compensating, Compensated, Completed, Failed, TimedOut.")]
        public string? Status { get; init; }

        [CommandOption("--type <sagaType>")]
        [Description("Filter by saga name / type (case-insensitive prefix match).")]
        public string? Type { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var result = await admin.GetSagaInstancesAsync(
            new PaginationRequest { Page = 1, PageSize = 500 },
            cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        // ── Apply client-side filters ─────────────────────────────────────────
        var sagas = result.Value!.Items.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(settings.Status))
            sagas = sagas.Where(s => s.Status.Equals(settings.Status, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(settings.Type))
            sagas = sagas.Where(s => s.SagaType.StartsWith(settings.Type, StringComparison.OrdinalIgnoreCase));

        var list = sagas.OrderByDescending(s => s.StartedAt).ToList();

        if (list.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No sagas found matching the filter.[/]");
            return 0;
        }

        // ── Render table ──────────────────────────────────────────────────────
        var titleParts = new List<string> { $"{list.Count} saga(s)" };
        if (!string.IsNullOrWhiteSpace(settings.Status)) titleParts.Add($"status={settings.Status}");
        if (!string.IsNullOrWhiteSpace(settings.Type))   titleParts.Add($"type={settings.Type}");

        var table = new Table()
            .Title($"[cyan]{string.Join(", ", titleParts)}[/]")
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Saga ID[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Type[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Status[/]").Centered())
            .AddColumn(new TableColumn("[bold]Step[/]").Centered())
            .AddColumn(new TableColumn("[bold]Started[/]").Centered())
            .AddColumn(new TableColumn("[bold]Completed[/]").Centered());

        foreach (var saga in list)
        {
            var idShort = saga.SagaId.Length > 20 ? saga.SagaId[..20] + "…" : saga.SagaId;
            table.AddRow(
                Markup.Escape(idShort),
                Markup.Escape(saga.SagaType),
                StatusBadge(saga.Status),
                Markup.Escape(saga.CurrentStep ?? "—"),
                saga.StartedAt.ToString("MM-dd HH:mm"),
                saga.CompletedAt.HasValue ? saga.CompletedAt.Value.ToString("MM-dd HH:mm") : "—");
        }

        AnsiConsole.Write(table);
        return 0;
    }

    internal static string StatusBadge(string status) => status.ToUpperInvariant() switch
    {
        "RUNNING"         => "[bold green]Running[/]",
        "COMPLETED"       => "[bold blue]Completed[/]",
        "FAILED"          => "[bold red]Failed[/]",
        "COMPENSATING"    => "[bold yellow]Compensating[/]",
        "COMPENSATED"     => "[yellow]Compensated[/]",
        "TIMEDOUT"        => "[bold orange3]TimedOut[/]",
        "WAITINGFORREPLY" => "[grey]WaitingForReply[/]",
        "NOTSTARTED"      => "[grey]NotStarted[/]",
        _                 => Markup.Escape(status)
    };
}
