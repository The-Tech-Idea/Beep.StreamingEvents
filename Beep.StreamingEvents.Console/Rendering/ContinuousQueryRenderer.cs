using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class ContinuousQueryRenderer
{
    internal static void RenderList(IEnumerable<ContinuousQueryDto> queries)
    {
        var items = queries.ToList();
        if (items.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No continuous queries found.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Name")
            .AddColumn("Kind")
            .AddColumn("Output Topic")
            .AddColumn("Created")
            .AddColumn("Status");

        foreach (var q in items)
            table.AddRow(
                Markup.Escape(q.Name),
                Markup.Escape(q.Kind),
                Markup.Escape(q.OutputTopic ?? "—"),
                q.CreatedAt.ToString("yyyy-MM-dd HH:mm"),
                StatusBadge(q.Status));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Total: {items.Count}[/]");
    }

    private static string StatusBadge(string status) => status?.ToLowerInvariant() switch
    {
        "running"  => "[green]Running[/]",
        "stopped"  => "[grey]Stopped[/]",
        "error"    => "[red]Error[/]",
        "starting" => "[yellow]Starting[/]",
        _          => Markup.Escape(status ?? "—")
    };
}
