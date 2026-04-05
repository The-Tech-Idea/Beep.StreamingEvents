using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class ConnectorHealthRenderer
{
    public static void Render(ConnectorHealthDto health)
    {
        AnsiConsole.MarkupLine("[cyan]Connector Health[/]");
        AnsiConsole.MarkupLine(
            $"  Total: [white]{health.TotalConnectors}[/]   " +
            $"Running: [green]{health.RunningConnectors}[/]   " +
            $"Failed: [red]{health.FailedConnectors}[/]   " +
            $"Paused: [yellow]{health.PausedConnectors}[/]");
        AnsiConsole.WriteLine();

        if (health.Entries.Count == 0)
            return;

        foreach (var e in health.Entries)
        {
            if (e.ConsecutiveErrors > 0 || e.Status == "Failed")
            {
                AnsiConsole.MarkupLine(
                    $"  [red]⚠ {Markup.Escape(e.Name)}[/]  — " +
                    $"{e.ConsecutiveErrors} consecutive error(s)" +
                    (string.IsNullOrEmpty(e.ErrorMessage)
                        ? ""
                        : $" — last: \"{Markup.Escape(e.ErrorMessage)}\""));
            }
        }
    }
}
