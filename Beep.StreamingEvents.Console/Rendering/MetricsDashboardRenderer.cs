using Spectre.Console;
using System.Text.Json;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders a <see cref="MetricsSnapshot"/> as a dashboard table, Prometheus text, or JSON.
/// </summary>
public static class MetricsDashboardRenderer
{
    public static void RenderSnapshot(MetricsSnapshot s)
    {
        AnsiConsole.MarkupLine($"[bold]Metrics Dashboard[/] — node: [dim]{s.NodeId}[/]  collected: [dim]{s.CollectedAt:HH:mm:ss}[/]");
        AnsiConsole.WriteLine();

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[bold]Metric[/]")
            .AddColumn(new TableColumn("[bold]Value[/]").RightAligned());

        table.AddRow("Messages In",          $"{s.TotalMessagesIn:N0}");
        table.AddRow("Messages Out",         $"{s.TotalMessagesOut:N0}");
        table.AddRow("Pending Messages",     $"{s.PendingMessages:N0}");
        table.AddRow("Stored Bytes",         FormatBytes(s.StoredBytes));
        table.AddRow("Topics",               $"{s.TopicCount}");
        table.AddRow("Active Consumer Grps", $"{s.ActiveConsumerGroups}");
        table.AddRow("Cluster Nodes",        $"{s.HealthyNodes}/{s.TotalNodes} healthy");
        table.AddRow("Faulted Nodes",        s.FaultedNodes > 0 ? $"[red]{s.FaultedNodes}[/]" : "0");
        table.AddRow("Outbox Pending",       $"{s.OutboxPending:N0}");
        table.AddRow("DLQ Total",            s.DlqTotal > 0 ? $"[yellow]{s.DlqTotal:N0}[/]" : "0");
        table.AddRow("Uptime",               $"{(int)s.Uptime.TotalHours}h {s.Uptime.Minutes}m {s.Uptime.Seconds}s");

        AnsiConsole.Write(table);
    }

    public static string RenderPrometheus(MetricsSnapshot s)
    {
        var exporter = new PrometheusExporter();
        return exporter.Export(s);
    }

    public static string RenderJson(MetricsSnapshot s) =>
        JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true });

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
        if (bytes >= 1024L * 1024)        return $"{bytes / (1024.0 * 1024):F2} MB";
        if (bytes >= 1024L)               return $"{bytes / 1024.0:F2} KB";
        return $"{bytes} B";
    }
}
