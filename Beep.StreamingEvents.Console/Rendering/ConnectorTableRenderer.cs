using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class ConnectorTableRenderer
{
    public static string StatusBadge(string status) => status switch
    {
        "Running" => "[green]✓ Running[/]",
        "Paused"  => "[yellow]‖ Paused[/]",
        "Failed"  => "[red]⚠ Failed[/]",
        "Stopped" => "[grey]■ Stopped[/]",
        _         => $"[grey]{Markup.Escape(status)}[/]"
    };

    public static void RenderList(IReadOnlyList<ConnectorSummaryDto> connectors)
    {
        if (connectors.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No connectors deployed.[/]");
            return;
        }

        AnsiConsole.MarkupLine($"[cyan]Connectors ({connectors.Count})[/]");
        AnsiConsole.WriteLine();

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[grey]Name[/]")
            .AddColumn("[grey]Type[/]")
            .AddColumn("[grey]Direction[/]")
            .AddColumn("[grey]Topic[/]")
            .AddColumn("[grey]Status[/]")
            .AddColumn("[grey]Tasks[/]")
            .AddColumn("[grey]Records[/]");

        foreach (var c in connectors)
        {
            table.AddRow(
                $"[white]{Markup.Escape(c.Name)}[/]",
                Markup.Escape(c.Type),
                Markup.Escape(c.Direction),
                Markup.Escape(c.Topic),
                StatusBadge(c.Status),
                c.TaskCount.ToString(),
                c.RecordsProcessed.ToString("N0"));
        }

        AnsiConsole.Write(table);
    }

    public static void RenderDetail(ConnectorDetailDto dto)
    {
        AnsiConsole.MarkupLine($"[cyan]Connector: {Markup.Escape(dto.Name)}[/]");
        AnsiConsole.WriteLine();

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(18));
        grid.AddColumn();

        void Row(string label, string value) =>
            grid.AddRow($"[grey]{label}[/]", value);

        Row("Type",       Markup.Escape(dto.Type));
        Row("Direction",  Markup.Escape(dto.Direction));
        Row("Topic",      Markup.Escape(dto.Topic));
        Row("Status",     StatusBadge(dto.Status));
        Row("Tasks",      dto.TaskCount.ToString());
        Row("Processed",  dto.RecordsProcessed.ToString("N0"));
        Row("Failed",     dto.RecordsFailed.ToString("N0"));

        if (dto.StartedAt.HasValue)
            Row("Started", dto.StartedAt.Value.ToString("yyyy-MM-dd HH:mm:ss") + " UTC");
        if (dto.LastActivity.HasValue)
            Row("Last Activity", dto.LastActivity.Value.ToString("yyyy-MM-dd HH:mm:ss") + " UTC");
        if (!string.IsNullOrEmpty(dto.ErrorMessage))
            Row("Error", $"[red]{Markup.Escape(dto.ErrorMessage)}[/]");

        AnsiConsole.Write(grid);

        if (dto.Config.Count > 0)
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine("[cyan]Configuration[/]");

            var cfgTable = new Table()
                .Border(TableBorder.Simple)
                .AddColumn("[grey]Key[/]")
                .AddColumn("[grey]Value[/]");

            foreach (var kv in dto.Config)
                cfgTable.AddRow(Markup.Escape(kv.Key), Markup.Escape(kv.Value));

            AnsiConsole.Write(cfgTable);
        }
    }
}
