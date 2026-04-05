using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class ObjectTableRenderer
{
    internal static void RenderList(IEnumerable<ObjectBucketSummaryDto> buckets)
    {
        var items = buckets.ToList();
        if (items.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No object buckets found.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Bucket")
            .AddColumn("Objects")
            .AddColumn("Total Size");

        foreach (var b in items)
            table.AddRow(
                Markup.Escape(b.BucketName),
                b.ObjectCount.ToString("N0"),
                FormatBytes(b.TotalSizeBytes));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Total: {items.Count}[/]");
    }

    internal static void RenderDetail(ObjectBucketDetailDto d)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Bucket:[/]      {Markup.Escape(d.BucketName)}"),
                new Markup($"[bold]Objects:[/]     {d.ObjectCount:N0}"),
                new Markup($"[bold]Total Size:[/]  {FormatBytes(d.TotalSizeBytes)}"),
                new Markup($"[bold]Chunk Size:[/]  {FormatBytes(d.DefaultChunkSizeBytes)}"),
                new Markup($"[bold]Max Obj Size:[/] {(d.MaxObjectSizeBytes.HasValue ? FormatBytes(d.MaxObjectSizeBytes.Value) : "—")}")))
        {
            Header = new PanelHeader("Object Bucket Detail"),
            Border = BoxBorder.Rounded
        };
        AnsiConsole.Write(panel);
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB",
        >= 1_048_576     => $"{bytes / 1_048_576.0:F1} MB",
        >= 1_024         => $"{bytes / 1_024.0:F1} KB",
        _                => $"{bytes} B"
    };
}
