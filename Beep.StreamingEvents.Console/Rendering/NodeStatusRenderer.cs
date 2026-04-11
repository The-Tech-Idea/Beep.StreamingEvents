using Spectre.Console;
using System.Runtime.InteropServices;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Encapsulates all Spectre.Console rendering for node status, config, and lifecycle panels.
/// </summary>
public static class NodeStatusRenderer
{
    // ── Status table ──────────────────────────────────────────────────────────

    public static Table BuildStatusTable(
        IBeepStreamNode node,
        string providerName,
        IReadOnlyDictionary<string, string>? effectiveSources = null)
    {
        var health  = node.GetHealth();
        var uptime  = FormatUptime(health.Uptime);
        var status  = FormatStatus(node.Status);
        var parts   = FormatPartitions(node.AssignedPartitions);
        var started = health.Uptime > TimeSpan.Zero
            ? DateTime.UtcNow.Subtract(health.Uptime).ToString("yyyy-MM-dd HH:mm:ss") + " UTC"
            : "—";

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]Node Status — {node.NodeId}[/]")
            .AddColumn(new TableColumn("[bold]Property[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Value[/]").LeftAligned())
            .AddRow("Node ID",             $"[aqua]{node.NodeId}[/]")
            .AddRow("Status",              status)
            .AddRow("Role",                node.Role.ToString())
            .AddRow("Storage Provider",    $"[green]{providerName}[/]")
            .AddRow("Uptime",              uptime)
            .AddRow("Topics",              health.TopicCount.ToString())
            .AddRow("Assigned Partitions", parts)
            .AddRow("Started At",          started);

            AddEffectiveSourceRow(table, "Node ID Source", effectiveSources, "node.id");
            AddEffectiveSourceRow(table, "Role Source", effectiveSources, "node.role");
            AddEffectiveSourceRow(table, "Storage Source", effectiveSources, "storage.provider");

            return table;
    }

    // ── Start panel ───────────────────────────────────────────────────────────

    public static Panel BuildStartPanel(IBeepStreamNode node, string providerName)
    {
        var content = new Markup(
            $"  [bold]ID[/]       :  [aqua]{node.NodeId}[/]\n" +
            $"  [bold]Role[/]     :  {node.Role}\n" +
            $"  [bold]Storage[/]  :  [green]{providerName}[/]\n" +
            $"  [bold]Started[/]  :  {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");

        return new Panel(content)
        {
            Header = new PanelHeader("[bold green]  Beep Streaming Node Started  [/]"),
            Border = BoxBorder.Rounded,
            Padding = new Padding(1, 0)
        };
    }

    // ── Stop panel ────────────────────────────────────────────────────────────

    public static Panel BuildStopPanel(string nodeId, string reason = "Clean shutdown")
    {
        var content = new Markup(
            $"  [bold]Node ID[/]  :  [aqua]{nodeId}[/]\n" +
            $"  [bold]Stopped[/]  :  {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC\n" +
            $"  [bold]Reason[/]   :  {reason}");

        return new Panel(content)
        {
            Header = new PanelHeader("[bold yellow]  Beep Streaming Node Stopped  [/]"),
            Border = BoxBorder.Rounded,
            Padding = new Padding(1, 0)
        };
    }

    // ── Config table ──────────────────────────────────────────────────────────

    public static Table BuildConfigTable(
        IReadOnlyDictionary<string, string> config,
        bool maskSecrets = true,
        IReadOnlyDictionary<string, string>? effectiveSources = null)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("[bold]Resolved Node Configuration[/]")
            .AddColumn(new TableColumn("[bold]Key[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Value[/]").LeftAligned());

        if (effectiveSources is not null)
            table.AddColumn(new TableColumn("[bold]Source[/]").LeftAligned());

        foreach (var kv in config.Where(kv => kv.Value is not null).OrderBy(kv => kv.Key))
        {
            var val = maskSecrets && IsSecret(kv.Key)
                ? "[grey]***[/]"
                : Markup.Escape(kv.Value ?? "");

            if (effectiveSources is not null)
            {
                effectiveSources.TryGetValue(kv.Key, out var source);
                table.AddRow(Markup.Escape(kv.Key), val, Markup.Escape(source ?? "—"));
            }
            else
            {
                table.AddRow(Markup.Escape(kv.Key), val);
            }
        }

        return table;
    }

    internal static Table BuildConfigSourceTable(IReadOnlyList<ConfigSourceLayer> layers)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("[bold]Effective Configuration Sources[/]")
            .AddColumn(new TableColumn("[bold]Source[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Status[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Winning Keys[/]").LeftAligned());

        foreach (var layer in layers)
        {
            var keys = layer.WinningKeys.Count == 0
                ? "—"
                : Markup.Escape(FormatWinningKeys(layer.WinningKeys));

            table.AddRow(
                Markup.Escape(layer.Label),
                FormatSourceState(layer.State),
                keys);
        }

        return table;
    }

    // ── Process info table ────────────────────────────────────────────────────

    public static Table BuildProcessTable()
    {
        return new Table()
            .Border(TableBorder.Rounded)
            .Title("[bold]Process[/]")
            .AddColumn("[bold]Property[/]")
            .AddColumn("[bold]Value[/]")
            .AddRow("Machine",  Environment.MachineName)
            .AddRow("OS",       RuntimeInformation.OSDescription)
            .AddRow("Runtime",  RuntimeInformation.FrameworkDescription)
            .AddRow("PID",      Environment.ProcessId.ToString());
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    public static string FormatUptime(TimeSpan ts)
    {
        if (ts <= TimeSpan.Zero) return "—";
        return $"{(int)ts.TotalHours}h {ts.Minutes:D2}m {ts.Seconds:D2}s";
    }

    public static string FormatStatus(NodeStatus status) => status switch
    {
        NodeStatus.Running  => "[bold green]✓ Running[/]",
        NodeStatus.Stopped  => "[bold red]✗ Stopped[/]",
        NodeStatus.Starting => "[yellow]◌ Starting[/]",
        NodeStatus.Stopping => "[yellow]◌ Stopping[/]",
        _                   => status.ToString()
    };

    public static string FormatPartitions(IReadOnlyDictionary<string, IReadOnlyList<int>> parts)
    {
        if (parts is null || parts.Count == 0) return "—";
        return string.Join("  ", parts.Select(kv =>
            $"[aqua]{kv.Key}[/]([grey]{string.Join(",", kv.Value)}[/])"));
    }

    private static readonly HashSet<string> _secretKeywords =
        new(StringComparer.OrdinalIgnoreCase)
        { "password", "secret", "connstr", "connectionstring", "apikey", "token" };

    private static bool IsSecret(string key) =>
        _secretKeywords.Any(w => key.Contains(w, StringComparison.OrdinalIgnoreCase));

    private static void AddEffectiveSourceRow(
        Table table,
        string label,
        IReadOnlyDictionary<string, string>? effectiveSources,
        string key)
    {
        if (effectiveSources is null || !effectiveSources.TryGetValue(key, out var source))
            return;

        table.AddRow(label, Markup.Escape(source));
    }

    private static string FormatSourceState(ConfigSourceState state) => state switch
    {
        ConfigSourceState.Active => "[green]active[/]",
        ConfigSourceState.Missing => "[grey]missing[/]",
        ConfigSourceState.NoOverrides => "[grey]no overrides[/]",
        _ => "[yellow]shadowed[/]",
    };

    private static string FormatWinningKeys(IReadOnlyList<string> keys)
    {
        if (keys.Count <= 4)
            return string.Join(", ", keys);

        return string.Join(", ", keys.Take(4)) + $" (+{keys.Count - 4} more)";
    }
}
