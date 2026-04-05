using Spectre.Console;
using System.Text.Json;
using TheTechIdea.Beep.StreamandEvents.Health;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders health check results as a Spectre.Console table or JSON.
/// </summary>
public static class HealthTableRenderer
{
    public static HealthStatus RenderTable(
        IReadOnlyList<(IHealthContributor Contributor, HealthCheckResult Result)> results,
        string nodeId)
    {
        var overall = results.Count == 0
            ? HealthStatus.Healthy
            : results.Select(r => r.Result.Status).Max();

        var overallColor = ColorFor(overall);
        AnsiConsole.MarkupLine($"[bold]Health Report[/] — node: [dim]{nodeId}[/]  overall: [{overallColor}]{overall}[/]");
        AnsiConsole.WriteLine();

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[bold]Component[/]")
            .AddColumn("[bold]Status[/]")
            .AddColumn("[bold]Detail[/]");

        foreach (var (c, r) in results)
        {
            var color = ColorFor(r.Status);
            table.AddRow(
                c.Name,
                $"[{color}]{r.Status}[/]",
                Markup.Escape(r.Detail));
        }

        AnsiConsole.Write(table);
        return overall;
    }

    public static string RenderJson(
        IReadOnlyList<(IHealthContributor Contributor, HealthCheckResult Result)> results,
        string nodeId)
    {
        var overall = results.Count == 0 ? HealthStatus.Healthy : results.Select(r => r.Result.Status).Max();
        var obj = new
        {
            nodeId,
            overall = overall.ToString(),
            collectedAt = DateTime.UtcNow,
            checks = results.Select(r => new
            {
                name   = r.Contributor.Name,
                status = r.Result.Status.ToString(),
                detail = r.Result.Detail
            }).ToList()
        };
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string ColorFor(HealthStatus s) => s switch
    {
        HealthStatus.Healthy   => "green",
        HealthStatus.Warning   => "yellow",
        HealthStatus.Unhealthy => "red",
        _                      => "white"
    };
}
