using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class KvTableRenderer
{
    internal static void RenderList(IEnumerable<KvBucketSummaryDto> buckets)
    {
        var items = buckets.ToList();
        if (items.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No KV buckets found.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Bucket")
            .AddColumn("Keys")
            .AddColumn("Revisions")
            .AddColumn("Size");

        foreach (var b in items)
            table.AddRow(
                Markup.Escape(b.BucketName),
                b.KeyCount.ToString("N0"),
                b.TotalRevisions.ToString("N0"),
                FormatBytes(b.SizeBytes));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Total: {items.Count}[/]");
    }

    internal static void RenderDetail(KvBucketDetailDto d)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Bucket:[/]     {Markup.Escape(d.BucketName)}"),
                new Markup($"[bold]Keys:[/]       {d.KeyCount:N0}"),
                new Markup($"[bold]Revisions:[/]  {d.TotalRevisions:N0}"),
                new Markup($"[bold]Size:[/]       {FormatBytes(d.SizeBytes)}"),
                new Markup($"[bold]History:[/]    {d.MaxHistoryPerKey}"),
                new Markup($"[bold]TTL:[/]        {(d.TtlSeconds.HasValue ? $"{d.TtlSeconds}s" : "—")}"),
                new Markup($"[bold]Max Size:[/]   {(d.MaxBucketSizeBytes.HasValue ? FormatBytes(d.MaxBucketSizeBytes.Value) : "—")}"),
                new Markup($"[bold]Max Keys:[/]   {d.MaxKeys?.ToString("N0") ?? "—"}")))
        {
            Header = new PanelHeader("KV Bucket Detail"),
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
