using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class GeoClusterTableRenderer
{
    internal static string RoleBadge(string role) => role?.ToLowerInvariant() switch
    {
        "primary" => "[green]Primary[/]",
        "mirror"  => "[blue]Mirror[/]",
        "peer"    => "[yellow]Peer[/]",
        _         => Markup.Escape(role ?? "—")
    };

    internal static string StatusBadge(string status) => status?.ToLowerInvariant() switch
    {
        "connected"    => "[green]Connected[/]",
        "disconnected" => "[red]Disconnected[/]",
        "syncing"      => "[yellow]Syncing[/]",
        _              => Markup.Escape(status ?? "—")
    };

    internal static void RenderList(IEnumerable<RemoteClusterDto> clusters)
    {
        var items = clusters.ToList();
        if (items.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No remote clusters registered.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Cluster ID")
            .AddColumn("Endpoint")
            .AddColumn("Region")
            .AddColumn("Role")
            .AddColumn("Status");

        foreach (var c in items)
            table.AddRow(
                Markup.Escape(c.ClusterId),
                Markup.Escape(c.Endpoint),
                Markup.Escape(c.Region),
                RoleBadge(c.Role),
                StatusBadge(c.Status));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Total: {items.Count}[/]");
    }

    internal static void RenderPolicies(IEnumerable<ReplicationPolicyDto> policies)
    {
        var items = policies.ToList();
        if (items.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No replication policies defined.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Policy")
            .AddColumn("Mode")
            .AddColumn("Source Topics")
            .AddColumn("Dest Clusters")
            .AddColumn("Status");

        foreach (var p in items)
            table.AddRow(
                Markup.Escape(p.PolicyName),
                Markup.Escape(p.Mode),
                Markup.Escape(string.Join(", ", p.SourceTopics ?? [])),
                Markup.Escape(string.Join(", ", p.DestinationClusters ?? [])),
                StatusBadge(p.Status));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Total: {items.Count}[/]");
    }
}
