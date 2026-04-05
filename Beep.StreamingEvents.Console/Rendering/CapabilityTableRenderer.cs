using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

public static class CapabilityTableRenderer
{
    public static Table BuildTable(IReadOnlyList<AdminCapabilityDto> capabilities)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]Capabilities ({capabilities.Count})[/]")
            .AddColumn(new TableColumn("[bold]Feature[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Availability[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Enabled[/]").Centered())
            .AddColumn(new TableColumn("[bold]Detail[/]").LeftAligned());

        foreach (var capability in capabilities)
        {
            var availabilityColor = capability.Availability.ToLowerInvariant() switch
            {
                "live" => "green",
                "optional" => "yellow",
                "restricted" => "orange1",
                _ => "white"
            };

            var enabledCell = capability.IsEnabled ? "[green]Yes[/]" : "[grey]No[/]";

            table.AddRow(
                $"[aqua]{Markup.Escape(capability.DisplayName)}[/]",
                $"[{availabilityColor}]{Markup.Escape(capability.Availability)}[/]",
                enabledCell,
                Markup.Escape(capability.Detail));
        }

        return table;
    }
}