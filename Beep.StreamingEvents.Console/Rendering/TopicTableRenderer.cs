using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// All Spectre.Console table builders for topic-related output.
/// </summary>
public static class TopicTableRenderer
{
    // ── Topic list (DTO) ──────────────────────────────────────────────────────

    public static Table BuildTopicListTable(IReadOnlyList<TopicSummaryDto> topics)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]Topics ({topics.Count})[/]")
            .AddColumn(new TableColumn("[bold]Name[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Partitions[/]").Centered())
            .AddColumn(new TableColumn("[bold]Replication[/]").Centered())
            .AddColumn(new TableColumn("[bold]Messages[/]").RightAligned());

        foreach (var t in topics)
        {
            table.AddRow(
                $"[aqua]{Markup.Escape(t.Name)}[/]",
                t.PartitionCount.ToString(),
                t.ReplicationFactor.ToString(),
                t.MessageCount.ToString("N0"));
        }

        return table;
    }

    // ── Topic describe (DTO) ──────────────────────────────────────────────────

    public static void RenderDescribe(TopicDetailDto d)
    {
        AnsiConsole.MarkupLine($"\n[bold]Topic:[/] [aqua]{Markup.Escape(d.Name)}[/]");
        AnsiConsole.MarkupLine($"  [bold]Partitions[/]   : {d.PartitionCount}");
        AnsiConsole.MarkupLine($"  [bold]Replication[/]  : {d.ReplicationFactor}");
        AnsiConsole.MarkupLine($"  [bold]Retention[/]    : {FormatRetention(d.RetentionPolicy)}");        AnsiConsole.MarkupLine($"  [bold]Messages[/]     : {d.MessageCount:N0}");
        AnsiConsole.MarkupLine($"  [bold]Total Size[/]   : {FormatBytes(d.TotalSizeBytes)}");
        if (d.CreatedAt.HasValue)
            AnsiConsole.MarkupLine($"  [bold]Created At[/]   : {d.CreatedAt.Value:yyyy-MM-dd HH:mm:ss} UTC");

        if (d.Config.Count > 0)
        {
            AnsiConsole.WriteLine();
            var cfgTable = new Table()
                .Border(TableBorder.Simple)
                .Title("[bold]Configuration[/]")
                .AddColumn("[bold]Key[/]")
                .AddColumn("[bold]Value[/]");
            foreach (var kv in d.Config)
                cfgTable.AddRow(kv.Key, Markup.Escape(kv.Value));
            AnsiConsole.Write(cfgTable);
        }

        if (d.Partitions.Count == 0)
            return;

        AnsiConsole.WriteLine();
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("[bold]Partition Details[/]")
            .AddColumn(new TableColumn("[bold]Partition[/]").Centered())
            .AddColumn(new TableColumn("[bold]Start Offset[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]End Offset[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Messages[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Leader[/]").Centered());

        foreach (var p in d.Partitions.OrderBy(p => p.PartitionId))
        {
            table.AddRow(
                p.PartitionId.ToString(),
                p.StartOffset.ToString("N0"),
                p.EndOffset.ToString("N0"),
                p.MessageCount.ToString("N0"),
                p.LeaderNodeId);
        }

        AnsiConsole.Write(table);
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        < 1024          => $"{bytes} B",
        < 1024 * 1024   => $"{bytes / 1024.0:F1} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):F1} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):F2} GB"
    };

    private static string FormatRetention(RetentionPolicyDto? policy)
    {
        if (policy is null) return "∞ (infinite)";
        var parts = new List<string>();
        if (policy.MaxAgeMs is > 0)
            parts.Add($"age={TimeSpan.FromMilliseconds(policy.MaxAgeMs.Value):g}");
        if (policy.MaxSizeBytes is > 0)
            parts.Add($"size={FormatBytes(policy.MaxSizeBytes.Value)}");
        if (policy.MaxMessageCount is > 0)
            parts.Add($"count={policy.MaxMessageCount.Value:N0}");
        if (!string.IsNullOrEmpty(policy.CleanupMode))
            parts.Add($"mode={policy.CleanupMode}");
        return parts.Count > 0 ? string.Join(", ", parts) : "∞ (infinite)";
    }

    // ── Topic list (legacy storage types) ─────────────────────────────────────

    public static Table BuildTopicListTable(IReadOnlyList<StoredTopicMetadata> topics)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]Topics ({topics.Count})[/]")
            .AddColumn(new TableColumn("[bold]Name[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Partitions[/]").Centered())
            .AddColumn(new TableColumn("[bold]Replication[/]").Centered())
            .AddColumn(new TableColumn("[bold]Retention[/]").RightAligned());

        foreach (var t in topics)
        {
            table.AddRow(
                $"[aqua]{Markup.Escape(t.TopicName)}[/]",
                t.PartitionCount.ToString(),
                (t.Config?.ReplicationFactor ?? 1).ToString(),
                FormatRetention(t.Config?.RetentionPeriod));
        }

        return table;
    }

    // ── Topic describe ────────────────────────────────────────────────────────

    public static void RenderDescribe(StoredTopicMetadata m)
    {
        AnsiConsole.MarkupLine($"\n[bold]Topic:[/] [aqua]{Markup.Escape(m.TopicName)}[/]");
        AnsiConsole.MarkupLine($"  [bold]Partitions[/]   : {m.PartitionCount}");
        AnsiConsole.MarkupLine($"  [bold]Replication[/]  : {m.Config?.ReplicationFactor ?? 1}");
        AnsiConsole.MarkupLine($"  [bold]Retention[/]    : {FormatRetention(m.Config?.RetentionPeriod)} "
            + $"[grey]({(m.Config?.RetentionPeriod.HasValue == true ? (long)m.Config.RetentionPeriod.Value.TotalMilliseconds : 0)} ms)[/]");
        AnsiConsole.MarkupLine($"  [bold]Compacted[/]    : {(m.Config?.IsCompacted == true ? "[yellow]yes[/]" : "no")}");
        AnsiConsole.MarkupLine($"  [bold]Created At[/]   : {m.CreatedAt:yyyy-MM-dd HH:mm:ss} UTC");

        if (m.PartitionHighWatermarks is null || m.PartitionHighWatermarks.Count == 0)
            return;

        AnsiConsole.WriteLine();
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("[bold]Partition Details[/]")
            .AddColumn(new TableColumn("[bold]Partition[/]").Centered())
            .AddColumn(new TableColumn("[bold]High Watermark[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Messages (est.)[/]").RightAligned());

        foreach (var kv in m.PartitionHighWatermarks.OrderBy(kv => kv.Key))
        {
            var hwm = kv.Value;
            table.AddRow(
                kv.Key.ToString(),
                hwm < 0 ? "—" : hwm.ToString(),
                hwm < 0 ? "0" : (hwm + 1).ToString());
        }

        AnsiConsole.Write(table);
    }

    // ── Offset lag table ──────────────────────────────────────────────────────

    public static Table BuildOffsetTable(
        StoredTopicMetadata meta,
        IReadOnlyList<ConsumerGroupOffsetInfo>? committed,
        string? groupId)
    {
        var caption = groupId is not null
            ? $"[bold]Offsets for [{Markup.Escape(meta.TopicName)}] — group: {Markup.Escape(groupId)}[/]"
            : $"[bold]High-water marks for [{Markup.Escape(meta.TopicName)}][/]";

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title(caption)
            .AddColumn(new TableColumn("[bold]Partition[/]").Centered())
            .AddColumn(new TableColumn("[bold]HWM[/]").RightAligned());

        if (groupId is not null)
        {
            table.AddColumn(new TableColumn("[bold]Committed[/]").RightAligned());
            table.AddColumn(new TableColumn("[bold]Lag[/]").RightAligned());
        }

        long totalLag = 0;

        foreach (var kv in (meta.PartitionHighWatermarks ?? new Dictionary<int, long>()).OrderBy(x => x.Key))
        {
            var hwm = kv.Value;
            if (groupId is null)
            {
                table.AddRow(kv.Key.ToString(), hwm.ToString());
                continue;
            }

            var ci = committed?.FirstOrDefault(c => c.Partition == kv.Key);
            var committed_off = ci?.CommittedOffset ?? -1;
            var lag = committed_off < 0 ? hwm + 1 : Math.Max(0, hwm - committed_off);
            totalLag += lag;

            var lagStr = lag == 0 ? "[green]0 ✓[/]"
                        : lag > 100 ? $"[red]{lag} ⚠[/]"
                        : $"[yellow]{lag}[/]";

            table.AddRow(
                kv.Key.ToString(),
                hwm.ToString(),
                committed_off < 0 ? "—" : committed_off.ToString(),
                lagStr);
        }

        if (groupId is not null)
            table.Caption = new TableTitle($"Total lag: [bold]{totalLag}[/]");

        return table;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    public static string FormatRetention(TimeSpan? ts)
    {
        if (ts is null || ts.Value <= TimeSpan.Zero) return "∞ (infinite)";
        if (ts.Value.TotalDays >= 1) return $"{ts.Value.TotalDays:F0} days";
        if (ts.Value.TotalHours >= 1) return $"{ts.Value.TotalHours:F0} hours";
        return $"{ts.Value.TotalMinutes:F0} minutes";
    }
}
