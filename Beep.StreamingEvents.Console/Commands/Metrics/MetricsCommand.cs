using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Metrics;

/// <summary>
/// beep-stream metrics
/// Collects and displays a stream engine metrics snapshot.
/// </summary>
internal sealed class MetricsCommand : AsyncCommand<MetricsCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--watch")]
        public bool Watch { get; init; }

        [CommandOption("--interval <seconds>")]
        [System.ComponentModel.DefaultValue(2)]
        public int Interval { get; init; } = 2;

        [CommandOption("--format <format>")]
        [System.ComponentModel.DefaultValue("table")]
        public string Format { get; init; } = "table";

        [CommandOption("--output <file>")]
        public string? Output { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var collector = PlatformHost.Services.GetService<IMetricsCollector>();
        if (collector == null)
        {
            AnsiConsole.MarkupLine("[red]IMetricsCollector is not registered.[/]");
            return 1;
        }

        async Task RunOnceAsync()
        {
            var snap = await collector.CollectAsync(cancellationToken).ConfigureAwait(false);

            string output = settings.Format.ToLowerInvariant() switch
            {
                "prometheus" => MetricsDashboardRenderer.RenderPrometheus(snap),
                "json"       => MetricsDashboardRenderer.RenderJson(snap),
                _            => null!
            };

            if (output != null)
                AnsiConsole.WriteLine(output);
            else
                MetricsDashboardRenderer.RenderSnapshot(snap);

            if (!string.IsNullOrWhiteSpace(settings.Output))
            {
                var text = output ?? MetricsDashboardRenderer.RenderJson(snap);
                await System.IO.File.WriteAllTextAsync(settings.Output, text, cancellationToken);
                AnsiConsole.MarkupLine($"[dim]Written to {settings.Output}[/]");
            }
        }

        if (!settings.Watch)
        {
            await RunOnceAsync();
            return 0;
        }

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
