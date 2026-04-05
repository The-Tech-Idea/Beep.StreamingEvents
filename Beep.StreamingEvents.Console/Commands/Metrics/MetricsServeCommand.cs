using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Console.Services;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Metrics;

/// <summary>
/// beep-stream metrics serve
/// Starts an HTTP server exposing /metrics (Prometheus) and /health (JSON).
/// </summary>
internal sealed class MetricsServeCommand : AsyncCommand<MetricsServeCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("-p|--port <port>")]
        [System.ComponentModel.DefaultValue(9090)]
        public int Port { get; init; } = 9090;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var server = PlatformHost.Services.GetService<HttpMetricsServer>();
        if (server == null)
        {
            AnsiConsole.MarkupLine("[red]HttpMetricsServer is not registered.[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]Metrics server starting on port {settings.Port}...[/]");
        AnsiConsole.MarkupLine("[dim]Endpoints: /metrics  /health — press Ctrl+C to stop[/]");

        try
        {
            await server.StartAsync(settings.Port, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { /* normal shutdown */ }

        AnsiConsole.MarkupLine("[dim]Metrics server stopped.[/]");
        return 0;
    }
}
