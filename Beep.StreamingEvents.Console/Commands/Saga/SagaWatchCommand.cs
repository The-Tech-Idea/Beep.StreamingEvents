using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Saga;

/// <summary>
/// beep-stream saga watch [--type &lt;sagaType&gt;] [--interval &lt;ms&gt;]
/// Live-tails saga state changes. Polls the store and shows new/changed sagas until Ctrl-C.
/// </summary>
internal sealed class SagaWatchCommand : AsyncCommand<SagaWatchCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--type <sagaType>")]
        [Description("Watch only sagas whose name starts with this value (case-insensitive).")]
        public string? Type { get; init; }

        [CommandOption("--interval <ms>")]
        [Description("Polling interval in milliseconds (default: 1000).")]
        public int Interval { get; init; } = 1000;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var store = PlatformHost.Services.GetService<ISagaStateStore<JsonElement>>();
        if (store == null)
        {
            AnsiConsole.MarkupLine("[red]Saga state store is not available.[/]");
            return 1;
        }

        var interval  = TimeSpan.FromMilliseconds(Math.Max(200, settings.Interval));
        var typeFilter = settings.Type;
        var seen      = new Dictionary<string, SagaStatus>(StringComparer.Ordinal);

        AnsiConsole.MarkupLine("[grey]Watching sagas…  [bold]Ctrl-C[/] to stop[/]");
        if (!string.IsNullOrWhiteSpace(typeFilter))
            AnsiConsole.MarkupLine($"[grey]Filter: type prefix = {Markup.Escape(typeFilter)}[/]");
        AnsiConsole.WriteLine();

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                // Collect fresh snapshot
                var current = new Dictionary<string, SagaInstance<JsonElement>>(StringComparer.Ordinal);

                foreach (var status in Enum.GetValues<SagaStatus>())
                {
                    await foreach (var saga in store.ListByStatusAsync(status, cancellationToken))
                    {
                        if (string.IsNullOrWhiteSpace(typeFilter)
                            || saga.SagaName.StartsWith(typeFilter, StringComparison.OrdinalIgnoreCase))
                        {
                            current[saga.SagaId] = saga;
                        }
                    }
                }

                // Emit new and changed
                foreach (var (id, saga) in current)
                {
                    if (!seen.TryGetValue(id, out var prevStatus))
                    {
                        // New saga
                        AnsiConsole.MarkupLine(SagaEventHistoryRenderer.FormatLine(saga));
                    }
                    else if (prevStatus != saga.Status)
                    {
                        // Status changed
                        AnsiConsole.MarkupLine(
                            $"{SagaEventHistoryRenderer.StatusBadge(saga.Status)} [grey]transition:[/] " +
                            $"[white]{Markup.Escape(id[..Math.Min(20, id.Length)])}[/]  " +
                            $"{SagaEventHistoryRenderer.StatusBadge(prevStatus)} → {SagaEventHistoryRenderer.StatusBadge(saga.Status)}");
                    }

                    seen[id] = saga.Status;
                }

                await Task.Delay(interval, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal Ctrl-C exit
        }

        AnsiConsole.MarkupLine("[grey]Watch stopped.[/]");
        return 0;
    }
}
