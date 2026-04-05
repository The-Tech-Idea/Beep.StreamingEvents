using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class ScheduleRenderer
{
    internal static void RenderList(IEnumerable<ScheduledMessageDto> messages)
    {
        var items = messages.ToList();
        if (items.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No scheduled messages found.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Schedule ID")
            .AddColumn("Topic")
            .AddColumn("Event ID")
            .AddColumn("Deliver At")
            .AddColumn("Status");

        foreach (var m in items)
            table.AddRow(
                Markup.Escape(m.ScheduleId),
                Markup.Escape(m.Topic),
                Markup.Escape(m.EventId),
                m.DeliverAt.ToString("yyyy-MM-dd HH:mm:ss"),
                StatusBadge(m.Status));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Total: {items.Count}[/]");
    }

    private static string StatusBadge(string status) => status?.ToLowerInvariant() switch
    {
        "pending"   => "[yellow]Pending[/]",
        "delivered" => "[green]Delivered[/]",
        "cancelled" => "[grey]Cancelled[/]",
        "failed"    => "[red]Failed[/]",
        _           => Markup.Escape(status ?? "—")
    };
}
