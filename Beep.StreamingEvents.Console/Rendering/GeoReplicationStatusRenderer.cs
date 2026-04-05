using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class GeoReplicationStatusRenderer
{
    internal static void Render(ReplicationPolicyStatusDto status)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Policy:[/]  {Markup.Escape(status.PolicyName)}"),
                new Markup($"[bold]Mode:[/]    {Markup.Escape(status.Mode)}"),
                new Markup($"[bold]State:[/]   {StateBadge(status.State)}"),
                new Markup($"[bold]Lag:[/]     {status.ReplicationLagMs} ms"),
                new Markup($"[bold]Throughput:[/] {status.ThroughputMsgPerSec} msg/s")))
        {
            Header = new PanelHeader("Replication Status"),
            Border = BoxBorder.Rounded
        };
        AnsiConsole.Write(panel);

        if (status.TopicStatuses is { Count: > 0 })
        {
            var table = new Table()
                .Border(TableBorder.Simple)
                .AddColumn("Topic")
                .AddColumn("Source Offset")
                .AddColumn("Dest Offset")
                .AddColumn("Lag")
                .AddColumn("State");

            foreach (var t in status.TopicStatuses)
                table.AddRow(
                    Markup.Escape(t.TopicName),
                    t.SourceOffset.ToString(),
                    t.DestOffset.ToString(),
                    $"{t.LagMs} ms",
                    StateBadge(t.State));

            AnsiConsole.Write(table);
        }
    }

    private static string StateBadge(string state) => state?.ToLowerInvariant() switch
    {
        "active"    => "[green]Active[/]",
        "paused"    => "[yellow]Paused[/]",
        "error"     => "[red]Error[/]",
        "catching-up" => "[blue]Catching-up[/]",
        _           => Markup.Escape(state ?? "—")
    };
}
