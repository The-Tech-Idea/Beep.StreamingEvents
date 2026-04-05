using Microsoft.Extensions.Configuration;
using Spectre.Console;
using System.Runtime.InteropServices;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Encapsulates all Spectre.Console rendering for node status, config, and lifecycle panels.
/// </summary>
public static class NodeStatusRenderer
{
    // ── Status table ──────────────────────────────────────────────────────────

    public static Table BuildStatusTable(IBeepStreamNode node, string providerName)
    {
        var health  = node.GetHealth();
        var uptime  = FormatUptime(health.Uptime);
        var status  = FormatStatus(node.Status);
        var parts   = FormatPartitions(node.AssignedPartitions);
        var started = health.Uptime > TimeSpan.Zero
            ? DateTime.UtcNow.Subtract(health.Uptime).ToString("yyyy-MM-dd HH:mm:ss") + " UTC"
            : "—";

        return new Table()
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

    public static Table BuildConfigTable(IConfiguration config, bool maskSecrets = true)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("[bold]Resolved Node Configuration[/]")
            .AddColumn(new TableColumn("[bold]Key[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Value[/]").LeftAligned());

        foreach (var kv in config.AsEnumerable().Where(kv => kv.Value is not null).OrderBy(kv => kv.Key))
        {
            var val = maskSecrets && IsSecret(kv.Key)
                ? "[grey]***[/]"
                : Markup.Escape(kv.Value ?? "");
            table.AddRow(Markup.Escape(kv.Key), val);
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
}
