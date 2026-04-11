using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class GeoReplicationStatusRenderer
{
    internal static void Render(ReplicationStatusDto status)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Policy:[/]  {Markup.Escape(status.PolicyName)}"),
                new Markup($"[bold]Messages:[/] {status.MessagesReplicated:N0}"),
                new Markup($"[bold]Bytes:[/]    {status.BytesReplicated:N0}"),
                new Markup($"[bold]Errors:[/]   {status.Errors:N0}"),
                new Markup($"[bold]Skipped:[/]  {status.Skipped:N0}"),
                new Markup($"[bold]Throughput:[/] {status.ThroughputPerSec:N2} msg/s"),
                new Markup($"[bold]Uptime:[/]   {FormatUptime(status.Uptime)}")))
        {
            Header = new PanelHeader("Replication Status"),
            Border = BoxBorder.Rounded
        };
        AnsiConsole.Write(panel);
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        if (uptime <= TimeSpan.Zero)
            return "—";

        return $"{(int)uptime.TotalHours}h {uptime.Minutes:D2}m {uptime.Seconds:D2}s";
    }
}
