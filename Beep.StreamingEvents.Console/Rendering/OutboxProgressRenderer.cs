using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders outbox dispatch and pending-entry displays via Spectre.Console.
/// </summary>
public static class OutboxProgressRenderer
{
    // ── Attempt colouring ──────────────────────────────────────────────────────

    public static Markup AttemptBadge(int attempts) => attempts switch
    {
        <= 1 => new Markup($"[white]{attempts}[/]"),
        <= 2 => new Markup($"[yellow]{attempts} ⚠[/]"),
        <= 5 => new Markup($"[red]{attempts} ⚠⚠[/]"),
        _    => new Markup($"[bold red]{attempts} !!!![/]")
    };

    public static string StatusBadge(string? status) => status?.ToLowerInvariant() switch
    {
        "pending"    => "[yellow]Pending[/]",
        "dispatched" => "[green]Dispatched[/]",
        "failed"     => "[red]Failed[/]",
        "abandoned"  => "[grey]Abandoned[/]",
        _            => $"[grey]{Markup.Escape(status ?? "unknown")}[/]"
    };

    // ── Pending table ─────────────────────────────────────────────────────────

    public static void RenderPendingTable(IReadOnlyList<OutboxRecord> records)
    {
        if (records.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]✔ No pending outbox entries.[/]");
            return;
        }

        var table = new Table()
            .Title($"[yellow]Pending Outbox Entries[/] ({records.Count})")
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Outbox ID[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Target Topic[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Event Type[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Created[/]").Centered())
            .AddColumn(new TableColumn("[bold]Attempt[/]").Centered())
            .AddColumn(new TableColumn("[bold]Status[/]").Centered());

        foreach (var r in records)
        {
            var id      = r.OutboxId.Length > 16 ? r.OutboxId[..16] + "…" : r.OutboxId;
            var eType   = r.EventType ?? "-";
            var topic   = r.Topic ?? "-";
            var attempt = AttemptBadge(r.AttemptCount).ToString() ?? r.AttemptCount.ToString();
            var status  = StatusBadge(r.Status) ?? "[grey]unknown[/]";

            table.AddRow(
                Markup.Escape(id),
                Markup.Escape(topic),
                Markup.Escape(eType),
                r.CreatedAt.ToString("MM-dd HH:mm:ss"),
                attempt,
                status);
        }

        AnsiConsole.Write(table);
    }

    // ── Dispatch summary ──────────────────────────────────────────────────────

    public static void RenderDispatchSummary(int succeeded, int failed, IReadOnlyList<string> failedIds)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[bold green]✓ Succeeded[/] : {succeeded}");
        if (failed > 0)
        {
            AnsiConsole.MarkupLine($"[bold red]✗ Failed[/]    : {failed}");
            foreach (var id in failedIds)
                AnsiConsole.MarkupLine($"  [red]•[/] {Markup.Escape(id)}");
        }
    }

    // ── Stats panel ───────────────────────────────────────────────────────────

    public static void RenderStats(
        int pendingCount,
        int totalCount,
        DateTime? oldestPending,
        double avgAttempts,
        int maxAttempts)
    {
        AnsiConsole.Write(new Rule("[bold]Outbox Statistics[/]").LeftJustified());

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(30));
        grid.AddColumn();

        grid.AddRow("[grey]Currently pending:[/]",       $"[yellow]{pendingCount}[/]");
        grid.AddRow("[grey]Total records in store:[/]",  $"[white]{totalCount}[/]");

        if (oldestPending.HasValue)
        {
            var age = DateTime.UtcNow - oldestPending.Value;
            grid.AddRow("[grey]Oldest pending entry:[/]",
                $"[white]{oldestPending.Value:yyyy-MM-dd HH:mm:ss} UTC[/] [grey]({FormatAge(age)} ago)[/]");
        }
        else
        {
            grid.AddRow("[grey]Oldest pending entry:[/]", "[grey](none)[/]");
        }

        grid.AddRow("[grey]Avg attempt count:[/]",    $"[white]{avgAttempts:F1}[/]");
        grid.AddRow("[grey]Max attempt count:[/]",    maxAttempts > 3
            ? $"[red]{maxAttempts}[/]"
            : $"[white]{maxAttempts}[/]");

        AnsiConsole.Write(grid);
    }

    private static string FormatAge(TimeSpan age)
    {
        if (age.TotalDays >= 1)    return $"{(int)age.TotalDays}d {age.Hours}h";
        if (age.TotalHours >= 1)   return $"{(int)age.TotalHours}h {age.Minutes}m";
        if (age.TotalMinutes >= 1) return $"{(int)age.TotalMinutes}m {age.Seconds}s";
        return $"{(int)age.TotalSeconds}s";
    }
}
