using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Saga;

/// <summary>
/// beep-stream saga stats
/// Shows counts of saga instances grouped by type and status.
/// </summary>
internal sealed class SagaStatsCommand : AsyncCommand<SagaStatsCommand.Settings>
{
    public sealed class Settings : CommandSettings { }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var store = PlatformHost.Services.GetService<ISagaStateStore<JsonElement>>();
        if (store == null)
        {
            AnsiConsole.MarkupLine("[red]Saga state store is not available.[/]");
            return 1;
        }

        // ── Collect all sagas ─────────────────────────────────────────────────
        // OrderBy status groups: Running + WaitingForReply first (active), then terminal
        var all = new List<SagaInstance<JsonElement>>();

        await AnsiConsole.Status()
            .StartAsync("Loading saga statistics…", async ctx =>
            {
                foreach (var status in Enum.GetValues<SagaStatus>())
                {
                    ctx.Status($"Querying {status} sagas…");
                    await foreach (var saga in store.ListByStatusAsync(status, cancellationToken))
                        all.Add(saga);
                }
            });

        if (all.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No sagas in store.[/]");
            return 0;
        }

        // ── Summary totals by status ──────────────────────────────────────────
        AnsiConsole.Write(new Rule("[bold]Saga Statistics[/]").LeftJustified());

        var totalByStatus = Enum.GetValues<SagaStatus>()
            .ToDictionary(s => s, s => 0);
        foreach (var saga in all)
            totalByStatus[saga.Status]++;

        var summaryGrid = new Grid();
        summaryGrid.AddColumn(new GridColumn().Width(22));
        summaryGrid.AddColumn(new GridColumn().Width(10));

        foreach (var (status, count) in totalByStatus.Where(kv => kv.Value > 0)
                     .OrderByDescending(kv => kv.Value))
        {
            summaryGrid.AddRow(SagaEventHistoryRenderer.StatusBadge(status), $"[white]{count}[/]");
        }
        summaryGrid.AddRow("[grey]─────────────────────[/]", "[grey]────[/]");
        summaryGrid.AddRow("[bold]Total[/]", $"[bold white]{all.Count}[/]");
        AnsiConsole.Write(summaryGrid);
        AnsiConsole.WriteLine();

        // ── By type breakdown ─────────────────────────────────────────────────
        var byType = all
            .GroupBy(s => string.IsNullOrWhiteSpace(s.SagaName) ? "(unknown)" : s.SagaName)
            .OrderByDescending(g => g.Count())
            .ToList();

        if (byType.Count > 0)
        {
            var table = new Table()
                .Title("[cyan]By Saga Type[/]")
                .Border(TableBorder.Rounded)
                .AddColumn(new TableColumn("[bold]Type[/]").LeftAligned());

            foreach (var status in Enum.GetValues<SagaStatus>())
                table.AddColumn(new TableColumn(SagaEventHistoryRenderer.StatusBadge(status)).Centered());

            table.AddColumn(new TableColumn("[bold]Total[/]").Centered());

            foreach (var group in byType)
            {
                var row = new List<string> { Markup.Escape(group.Key) };
                foreach (var status in Enum.GetValues<SagaStatus>())
                {
                    var cnt = group.Count(s => s.Status == status);
                    row.Add(cnt > 0 ? cnt.ToString() : "[grey]-[/]");
                }
                row.Add($"[white]{group.Count()}[/]");
                table.AddRow(row.ToArray());
            }

            AnsiConsole.Write(table);
        }

        return 0;
    }
}
