using Spectre.Console;
using Spectre.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Builds Spectre.Console tables / panels for consumer-lag data.
/// </summary>
public static class LagDashboardRenderer
{
    // ── Lag colour helpers ────────────────────────────────────────────────────

    public static string LagMarkup(long lag) => lag switch
    {
        0          => "[bold green]0 ✓[/]",
        <= 100     => $"[yellow]{lag} ⚠[/]",
        _          => $"[bold red]{lag} ⚠⚠[/]"
    };

    public static string TotalLagMarkup(long total) => total switch
    {
        0      => "[bold green]0 ✓[/]",
        <= 100 => $"[yellow]{total} ⚠[/]",
        _      => $"[bold red]{total} ⚠⚠[/]"
    };

    // ── Single-group partition table ──────────────────────────────────────────

    public static Table BuildPartitionTable(
        string groupId,
        IReadOnlyList<PartitionLag> lags)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Topic[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Partition[/]").Centered())
            .AddColumn(new TableColumn("[bold]HWM[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Committed[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Lag[/]").RightAligned());

        long total = 0;
        foreach (var p in lags)
        {
            total += p.Lag;
            table.AddRow(
                Markup.Escape(p.TopicName),
                p.Partition.ToString(),
                p.Hwm.ToString("N0"),
                p.Committed < 0 ? "—" : p.Committed.ToString("N0"),
                LagMarkup(p.Lag));
        }

        table.Caption($"Group [bold]{Markup.Escape(groupId)}[/]  |  Total lag: {TotalLagMarkup(total)}");
        return table;
    }

    // ── Single-group partition table (DTO overload) ─────────────────────────

    public static Table BuildPartitionTable(
        string groupId,
        IReadOnlyList<PartitionLagDto> lags)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Topic[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Partition[/]").Centered())
            .AddColumn(new TableColumn("[bold]End Offset[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Current[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Lag[/]").RightAligned());

        long total = 0;
        foreach (var p in lags)
        {
            total += p.Lag;
            table.AddRow(
                Markup.Escape(p.Topic),
                p.Partition.ToString(),
                p.EndOffset.ToString("N0"),
                p.CurrentOffset < 0 ? "—" : p.CurrentOffset.ToString("N0"),
                LagMarkup(p.Lag));
        }

        table.Caption($"Group [bold]{Markup.Escape(groupId)}[/]  |  Total lag: {TotalLagMarkup(total)}");
        return table;
    }

    // ── Multi-group summary table (for cg list / cg watch) ───────────────────

    public static Table BuildSummaryTable(
        IEnumerable<(string GroupId, string Topics, long TotalLag, string State)> rows)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Group ID[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]State[/]").Centered())
            .AddColumn(new TableColumn("[bold]Topics[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Total Lag[/]").RightAligned());

        foreach (var (groupId, topics, totalLag, state) in rows)
        {
            table.AddRow(
                Markup.Escape(groupId),
                state,
                string.IsNullOrEmpty(topics) ? "—" : Markup.Escape(topics),
                TotalLagMarkup(totalLag));
        }

        return table;
    }

    // ── Multi-group summary table (DTO overload) ─────────────────────────────

    public static Table BuildSummaryTable(IReadOnlyList<ConsumerGroupSummaryDto> groups)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Group ID[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]State[/]").Centered())
            .AddColumn(new TableColumn("[bold]Members[/]").Centered())
            .AddColumn(new TableColumn("[bold]Topics[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Total Lag[/]").RightAligned());

        foreach (var g in groups)
        {
            table.AddRow(
                Markup.Escape(g.GroupId),
                g.State,
                g.MemberCount.ToString(),
                g.Topics.Count == 0 ? "—" : Markup.Escape(string.Join(", ", g.Topics)),
                TotalLagMarkup(g.TotalLag));
        }

        return table;
    }

    // ── Live watch panel ──────────────────────────────────────────────────────

    public static Panel BuildWatchPanel(
        IEnumerable<(string GroupId, IReadOnlyList<PartitionLag> Lags)> groups,
        DateTime updatedAt)
    {
        var grid = new Grid();
        grid.AddColumn();

        foreach (var (groupId, lags) in groups)
        {
            long total = 0;
            var parts = new List<string>();
            foreach (var p in lags)
            {
                total += p.Lag;
                parts.Add($"[grey]{p.TopicName}[/] [[{p.Partition}]]: {LagMarkup(p.Lag)}");
            }

            var row = $"[bold]{Markup.Escape(groupId),22}[/]  " +
                      (parts.Count == 0 ? "[grey]no offsets[/]" : string.Join("  ", parts)) +
                      $"  = {TotalLagMarkup(total)}";
            grid.AddRow(row);
        }

        grid.AddRow($"[grey]Last updated: {updatedAt:yyyy-MM-dd HH:mm:ss} UTC[/]");

        return new Panel(grid)
            .Header(new PanelHeader("[bold]Consumer Group Lag Dashboard[/]  [grey]↻ refreshes every 1 s   Ctrl-C to stop[/]"))
            .Border(BoxBorder.Rounded);
    }
}
