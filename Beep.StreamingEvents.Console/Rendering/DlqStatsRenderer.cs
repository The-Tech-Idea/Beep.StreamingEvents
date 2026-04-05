using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders a reason breakdown statistics table for a DLQ topic.
/// </summary>
public static class DlqStatsRenderer
{
    public static void Render(
        string dlqTopic,
        long totalDepth,
        IEnumerable<DlqEnvelope<object>> envelopes)
    {
        var reasons = envelopes
            .GroupBy(e => string.IsNullOrWhiteSpace(e.FailureReason) ? "(unknown)" : e.FailureReason)
            .Select(g => (Reason: g.Key, Count: g.Count()))
            .OrderByDescending(x => x.Count)
            .ToList();

        int total = reasons.Sum(r => r.Count);

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]DLQ Stats: {Markup.Escape(dlqTopic)}[/]  (depth: {totalDepth})")
            .AddColumn(new TableColumn("[bold]Failure Reason[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Count[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]%[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Bar[/]").LeftAligned());

        foreach (var (reason, count) in reasons)
        {
            double pct = total > 0 ? (double)count / total : 0.0;
            int barLen = (int)Math.Round(pct * 30);
            string bar = new string('█', barLen) + new string('░', 30 - barLen);

            var color = reason.Contains("Timeout") ? "yellow"
                      : reason.Contains("unauth", StringComparison.OrdinalIgnoreCase) ? "red"
                      : reason == "(unknown)" ? "grey"
                      : "cyan";

            table.AddRow(
                $"[{color}]{Markup.Escape(reason)}[/]",
                count.ToString(),
                $"{pct:P1}",
                $"[{color}]{bar}[/]");
        }

        AnsiConsole.Write(table);
    }
}
