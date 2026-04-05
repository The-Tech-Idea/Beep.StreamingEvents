using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class QueryResultRenderer
{
    internal static void Render(QueryResultDto qr)
    {
        if (!qr.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Query error:[/] {Markup.Escape(qr.ErrorMessage ?? "Unknown")}");
            return;
        }

        if (qr.ColumnNames.Count == 0 || qr.Rows.Count == 0)
        {
            AnsiConsole.MarkupLine($"[grey]Empty result set ({qr.ElapsedMs} ms)[/]");
            return;
        }

        var table = new Table().Border(TableBorder.Rounded);
        foreach (var col in qr.ColumnNames)
            table.AddColumn(Markup.Escape(col));

        foreach (var row in qr.Rows)
        {
            var cells = qr.ColumnNames
                .Select(c => Markup.Escape(row.TryGetValue(c, out var v) ? v?.ToString() ?? "null" : ""))
                .ToArray();
            table.AddRow(cells);
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]{qr.Rows.Count} row(s)  |  mode: {Markup.Escape(qr.Mode)}  |  {qr.ElapsedMs} ms[/]");
    }

    internal static void RenderPlan(ExecutionPlanDto plan)
    {
        if (plan.Steps.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]Empty execution plan.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("#")
            .AddColumn("Operation")
            .AddColumn("Description")
            .AddColumn("Est. Cost");

        foreach (var s in plan.Steps)
            table.AddRow(
                s.Step.ToString(),
                Markup.Escape(s.Operation),
                Markup.Escape(s.Description),
                s.EstCost.ToString("F2"));

        AnsiConsole.Write(table);
    }
}
