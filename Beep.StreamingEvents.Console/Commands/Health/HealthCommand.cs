using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Health;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Health;

/// <summary>
/// beep-stream health
/// Runs all health contributors and displays a status table.
/// Exit code: 0=Healthy, 1=Warning, 2=Unhealthy.
/// </summary>
internal sealed class HealthCommand : AsyncCommand<HealthCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--watch")]
        public bool Watch { get; init; }

        [CommandOption("--interval <seconds>")]
        [System.ComponentModel.DefaultValue(5)]
        public int Interval { get; init; } = 5;

        [CommandOption("--format <format>")]
        [System.ComponentModel.DefaultValue("table")]
        public string Format { get; init; } = "table";
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var contributors = PlatformHost.Services
            .GetServices<IHealthContributor>()
            .ToList();

        if (contributors.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No health contributors registered.[/]");
            return 0;
        }

        var nodeId = PlatformHost.Services
            .GetService<TheTechIdea.Beep.StreamandEvents.IBeepStreamCluster>()
            ?.ClusterId ?? Environment.MachineName;

        async Task<int> RunOnceAsync()
        {
            var results = new List<(IHealthContributor, HealthCheckResult)>();
            await Parallel.ForEachAsync(contributors, cancellationToken, async (c, ct) =>
            {
                var r = await c.CheckAsync(ct).ConfigureAwait(false);
                lock (results) results.Add((c, r));
            });
            results.Sort((a, b) => string.Compare(a.Item1.Name, b.Item1.Name, StringComparison.Ordinal));

            if (settings.Format.Equals("json", StringComparison.OrdinalIgnoreCase))
            {
                AnsiConsole.WriteLine(HealthTableRenderer.RenderJson(results, nodeId));
                var worst = results.Select(r => r.Item2.Status).DefaultIfEmpty(HealthStatus.Healthy).Max();
                return (int)worst;
            }
            else
            {
                var overall = HealthTableRenderer.RenderTable(results, nodeId);
                return (int)overall;
            }
        }

        if (!settings.Watch)
            return await RunOnceAsync();

        // Watch mode
        var interval = TimeSpan.FromSeconds(Math.Max(1, settings.Interval));
        while (!cancellationToken.IsCancellationRequested)
        {
            System.Console.Clear();
            await RunOnceAsync();
            AnsiConsole.MarkupLine($"\n[dim]Refreshing every {settings.Interval}s — press Ctrl+C to stop[/]");
            try { await Task.Delay(interval, cancellationToken); }
            catch (OperationCanceledException) { break; }
        }
        return 0;
    }
}
