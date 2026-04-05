using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class QuotaRenderer
{
    internal static void RenderQuota(TenantQuotaDto q)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Tenant:[/]        {Markup.Escape(q.TenantId)}"),
                new Markup($"[bold]Max Topics:[/]    {q.MaxTopics?.ToString("N0") ?? "—"}"),
                new Markup($"[bold]Max Part/Topic:[/] {q.MaxPartitionsPerTopic?.ToString("N0") ?? "—"}"),
                new Markup($"[bold]Max Storage:[/]   {(q.MaxStorageBytes.HasValue ? FormatBytes(q.MaxStorageBytes.Value) : "—")}"),
                new Markup($"[bold]Max Msg/sec:[/]   {q.MaxMessagesPerSecond?.ToString("N0") ?? "—"}"),
                new Markup($"[bold]Max CG:[/]        {q.MaxConsumerGroups?.ToString("N0") ?? "—"}"),
                new Markup($"[bold]Enforcement:[/]   {Markup.Escape(q.Enforcement)}")))
        {
            Header = new PanelHeader("Tenant Quota"),
            Border = BoxBorder.Rounded
        };
        AnsiConsole.Write(panel);
    }

    internal static void RenderUsage(TenantUsageDto u)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Tenant:[/]    {Markup.Escape(u.TenantId)}"),
                new Markup($"[bold]Topics:[/]    {u.TopicCount}"),
                new Markup($"[bold]Storage:[/]   {FormatBytes(u.StorageBytes)}"),
                new Markup($"[bold]Msg/sec:[/]   {u.CurrentMessagesPerSecond:F1}"),
                new Markup($"[bold]CG Count:[/]  {u.ConsumerGroupCount}")))
        {
            Header = new PanelHeader("Tenant Usage"),
            Border = BoxBorder.Rounded
        };
        AnsiConsole.Write(panel);

        if (u.UsagePercentages is { Count: > 0 })
        {
            var table = new Table()
                .Border(TableBorder.Simple)
                .AddColumn("Metric")
                .AddColumn("Usage %");

            foreach (var (key, pct) in u.UsagePercentages)
            {
                var bar = pct >= 90 ? $"[red]{pct:F1}%[/]" :
                          pct >= 70 ? $"[yellow]{pct:F1}%[/]" :
                                      $"[green]{pct:F1}%[/]";
                table.AddRow(Markup.Escape(key), bar);
            }

            AnsiConsole.Write(table);
        }
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB",
        >= 1_048_576     => $"{bytes / 1_048_576.0:F1} MB",
        >= 1_024         => $"{bytes / 1_024.0:F1} KB",
        _                => $"{bytes} B"
    };
}
