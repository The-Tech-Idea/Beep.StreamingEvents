using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Console.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Wraps <see cref="AnsiConsole.Progress"/> to display a live rate/ETA panel
/// while <see cref="LoadGeneratorService"/> produces messages.
/// </summary>
public static class ProduceProgressRenderer
{
    public static async Task<int> RunAsync(
        LoadGeneratorService service,
        IStreamStorageProvider storage,
        string topic,
        int partition,
        int partitionCount,
        int count,
        int rate,
        string? template,
        CancellationToken ct)
    {
        int errors = 0;

        await AnsiConsole.Progress()
            .AutoRefresh(true)
            .HideCompleted(false)
            .Columns(
                new TaskDescriptionColumn(),
                new ProgressBarColumn(),
                new PercentageColumn(),
                new RemainingTimeColumn(),
                new SpinnerColumn())
            .StartAsync(async ctx =>
            {
                var task = ctx.AddTask(
                    $"Producing to [cyan]{Markup.Escape(topic)}[/]",
                    maxValue: count);

                var progress = new Progress<LoadGeneratorService.GenProgress>(p =>
                {
                    task.Value       = p.Produced;
                    task.Description =
                        $"[cyan]{Markup.Escape(topic)}[/] " +
                        $"[grey]{p.Produced}/{p.Total}[/]" +
                        (p.Errors > 0 ? $" [red]{p.Errors} err[/]" : string.Empty);
                });

                errors = await service.RunAsync(
                    storage, topic,
                    partition, partitionCount,
                    count, rate, template,
                    progress, ct);
            });

        return errors;
    }
}
