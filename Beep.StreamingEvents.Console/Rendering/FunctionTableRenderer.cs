using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class FunctionTableRenderer
{
    internal static string StatusBadge(string status) => status?.ToLowerInvariant() switch
    {
        "running"  => "[green]Running[/]",
        "stopped"  => "[grey]Stopped[/]",
        "paused"   => "[yellow]Paused[/]",
        "error"    => "[red]Error[/]",
        "deploying" => "[blue]Deploying[/]",
        _          => Markup.Escape(status ?? "—")
    };

    internal static void RenderList(IEnumerable<FunctionSummaryDto> functions)
    {
        var items = functions.ToList();
        if (items.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No functions deployed.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Name")
            .AddColumn("Type")
            .AddColumn("Input")
            .AddColumn("Output")
            .AddColumn("Parallel")
            .AddColumn("Processed")
            .AddColumn("Errors")
            .AddColumn("Status");

        foreach (var f in items)
            table.AddRow(
                Markup.Escape(f.Name),
                Markup.Escape(f.Type),
                Markup.Escape(f.InputTopic),
                Markup.Escape(f.OutputTopic),
                f.Parallelism.ToString(),
                f.MessagesProcessed.ToString("N0"),
                f.ErrorCount > 0 ? $"[red]{f.ErrorCount:N0}[/]" : "0",
                StatusBadge(f.Status));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Total: {items.Count}[/]");
    }

    internal static void RenderDetail(FunctionDetailDto d)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Name:[/]        {Markup.Escape(d.Name)}"),
                new Markup($"[bold]Type:[/]        {Markup.Escape(d.Type)}"),
                new Markup($"[bold]Status:[/]      {StatusBadge(d.Status)}"),
                new Markup($"[bold]Input:[/]       {Markup.Escape(d.InputTopic)}"),
                new Markup($"[bold]Output:[/]      {Markup.Escape(d.OutputTopic)}"),
                new Markup($"[bold]Dead Letter:[/] {Markup.Escape(d.DeadLetterTopic ?? "—")}"),
                new Markup($"[bold]Parallelism:[/] {d.Parallelism}"),
                new Markup($"[bold]Class:[/]       {Markup.Escape(d.ClassName ?? "—")}"),
                new Markup($"[bold]Expression:[/]  {Markup.Escape(d.Expression ?? "—")}"),
                new Markup($"[bold]Processed:[/]   {d.MessagesProcessed:N0}"),
                new Markup($"[bold]Errors:[/]      {(d.ErrorCount > 0 ? $"[red]{d.ErrorCount:N0}[/]" : "0")}"),
                new Markup($"[bold]Last Error:[/]  {Markup.Escape(d.LastError ?? "—")}"),
                new Markup($"[bold]Deployed At:[/] {d.DeployedAt:yyyy-MM-dd HH:mm:ss}")))
        {
            Header = new PanelHeader("Function Detail"),
            Border = BoxBorder.Rounded
        };
        AnsiConsole.Write(panel);

        if (d.Properties is { Count: > 0 })
        {
            var table = new Table()
                .Border(TableBorder.Simple)
                .AddColumn("Property")
                .AddColumn("Value");

            foreach (var (key, val) in d.Properties)
                table.AddRow(Markup.Escape(key), Markup.Escape(val));

            AnsiConsole.Write(table);
        }
    }
}
