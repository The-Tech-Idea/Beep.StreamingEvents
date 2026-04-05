using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders paginated DLQ inspection tables and interactive prompts.
/// </summary>
public static class DlqInspectRenderer
{
    public const int PageSize = 20;

    /// <summary>
    /// Builds a Spectre table for one page of DLQ envelopes.
    /// </summary>
    public static Table BuildPage(
        string dlqTopic,
        IReadOnlyList<DlqEnvelope<object>> entries,
        int page,
        int totalPages)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]DLQ: {Markup.Escape(dlqTopic)}[/]  Page {page}/{totalPages}")
            .AddColumn(new TableColumn("[bold]#[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Offset[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Arrived[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Retries[/]").Centered())
            .AddColumn(new TableColumn("[bold]Error Reason[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Payload Preview[/]").LeftAligned());

        int idx = (page - 1) * PageSize + 1;
        foreach (var e in entries)
        {
            var preview = e.OriginalPayload is string s
                ? Markup.Escape(s.Length > 30 ? s[..30] + "…" : s)
                : Markup.Escape(e.OriginalPayload?.ToString() ?? "—");

            var reason = Markup.Escape(e.FailureReason ?? "—");
            var reasonMarkup = reason.Contains("Failed") ? $"[red]{reason}[/]" : $"[yellow]{reason}[/]";

            table.AddRow(
                idx.ToString(),
                e.OriginalOffset.ToString(),
                e.LastFailureAt.ToString("yyyy-MM-dd HH:mm:ss"),
                e.RetryCount.ToString(),
                reasonMarkup,
                preview);
            idx++;
        }

        return table;
    }

    /// <summary>
    /// Renders the interactive footer options under the table.
    /// </summary>
    public static void PrintNavigation(int page, int totalPages)
    {
        AnsiConsole.MarkupLine(
            "[grey][[n][/] Next  [grey][[p][/] Prev  [grey][[r <#>][/] Replay one  [grey][[q][/] Quit[/]");
    }
}
