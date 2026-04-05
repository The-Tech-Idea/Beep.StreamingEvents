using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Dlq;

/// <summary>
/// beep-stream dlq watch [&lt;dlq-topic&gt;] [--interval &lt;ms&gt;]
/// Live-tail new arrivals on a DLQ topic (Ctrl-C to stop).
/// </summary>
internal sealed class DlqWatchCommand : AsyncCommand<DlqWatchCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "[dlq-topic]")]
        [Description("The DLQ topic to watch. If omitted, watches all .dlq topics.")]
        public string? DlqTopic { get; init; }

        [CommandOption("--interval <ms>")]
        [Description("Poll interval in milliseconds (default: 1000).")]
        public int IntervalMs { get; init; } = 1000;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var dlq     = PlatformHost.Services.GetService<IDlqReprocessor>();
        var storage = PlatformHost.Services.GetService<IStreamStorageProvider>();

        if (dlq == null)
        {
            AnsiConsole.MarkupLine("[red]DLQ reprocessor service unavailable.[/]");
            return 1;
        }

        // Resolve topics to watch
        List<string> targets;
        if (!string.IsNullOrWhiteSpace(settings.DlqTopic))
        {
            targets = [settings.DlqTopic];
        }
        else if (storage != null)
        {
            var all = await storage.ListTopicsAsync(cancellationToken).ConfigureAwait(false);
            targets = all.Where(t => t.EndsWith(".dlq", StringComparison.OrdinalIgnoreCase)).ToList();
        }
        else
        {
            AnsiConsole.MarkupLine("[yellow]Specify a dlq-topic or ensure storage provider is registered.[/]");
            return 1;
        }

        if (targets.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No .dlq topics to watch. Produce some failing messages first.[/]");
            return 0;
        }

        var topicList = string.Join(", ", targets.Select(Markup.Escape));
        AnsiConsole.MarkupLine($"[bold]Watching DLQ:[/] [cyan]{topicList}[/]  [grey](Ctrl-C to stop)[/]\n");

        var interval = TimeSpan.FromMilliseconds(Math.Max(100, settings.IntervalMs));
        var svc      = new DlqWatchService(dlq, interval);

        // Run all watchers concurrently
        var tasks = targets.Select(topic =>
            svc.WatchAsync(
                topic,
                onArrival: env =>
                {
                    AnsiConsole.MarkupLine(
                        $"[grey]{DateTimeOffset.Now:HH:mm:ss}[/] " +
                        $"[cyan]{Markup.Escape(topic)}[/] " +
                        $"off=[yellow]{env.OriginalOffset}[/] " +
                        $"retry=[bold]{env.RetryCount}[/] " +
                        $"reason=[red]{Markup.Escape(env.FailureReason ?? "—")}[/] " +
                        $"id={Markup.Escape(env.OriginalEventId ?? "—")}");
                    return Task.CompletedTask;
                },
                ct: cancellationToken)).ToArray();

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { /* user Ctrl-C */ }

        AnsiConsole.MarkupLine("[grey]Watch stopped.[/]");
        return 0;
    }
}
