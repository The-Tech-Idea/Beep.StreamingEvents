using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Saga;

/// <summary>
/// beep-stream saga retry &lt;sagaId&gt;
/// Resets a failed/timed-out saga to Running so it can re-enter the state machine.
/// </summary>
internal sealed class SagaRetryCommand : AsyncCommand<SagaRetryCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<sagaId>")]
        [Description("The failed saga instance ID to retry.")]
        public string SagaId { get; init; } = string.Empty;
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

        var saga = await store.LoadAsync(settings.SagaId, cancellationToken);
        if (saga is null)
        {
            AnsiConsole.MarkupLine($"[red]Saga '[white]{Markup.Escape(settings.SagaId)}[/]' not found.[/]");
            return 1;
        }

        if (saga.Status is not (SagaStatus.Failed or SagaStatus.TimedOut))
        {
            AnsiConsole.MarkupLine(
                $"[yellow]Saga is {SagaEventHistoryRenderer.StatusBadge(saga.Status)} — only Failed or TimedOut sagas can be retried.[/]");
            return 1;
        }

        var prevStatus     = saga.Status;
        var expectedVersion = saga.Version;
        saga.Status        = SagaStatus.Running;
        saga.FailureReason = null;
        saga.LastUpdatedAt = DateTimeOffset.UtcNow;
        saga.Version++;

        try
        {
            await store.SaveAsync(saga, expectedVersion, cancellationToken);
        }
        catch (SagaConcurrencyException ex)
        {
            AnsiConsole.MarkupLine($"[red]Concurrency conflict: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine(
            $"[bold green]✔ Retry triggered[/]  [white]{Markup.Escape(settings.SagaId)}[/]  " +
            $"{SagaEventHistoryRenderer.StatusBadge(prevStatus)} → {SagaEventHistoryRenderer.StatusBadge(SagaStatus.Running)}");
        return 0;
    }
}
