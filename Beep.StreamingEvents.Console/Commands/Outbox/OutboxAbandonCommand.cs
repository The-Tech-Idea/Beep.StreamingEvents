using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Outbox;

/// <summary>
/// beep-stream outbox abandon &lt;outboxId&gt; [--yes]
/// Marks an outbox entry as permanently failed so it will not be dispatched again.
/// Note: the underlying IOutboxStore marks the record via MarkFailedAsync with a
/// reason of "Manually abandoned via CLI".
/// </summary>
internal sealed class OutboxAbandonCommand : AsyncCommand<OutboxAbandonCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<outboxId>")]
        [Description("The outbox entry ID to abandon.")]
        public string OutboxId { get; init; } = string.Empty;

        [CommandOption("--yes")]
        [Description("Skip the confirmation prompt.")]
        public bool Yes { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var store = PlatformHost.Services.GetService<IOutboxStore>();
        if (store == null)
        {
            AnsiConsole.MarkupLine("[red]Outbox store is not available.[/]");
            return 1;
        }

        // Verify the record exists and is in a pendable state
        var pending = await store.FetchPendingAsync(int.MaxValue, cancellationToken);
        var record  = pending.FirstOrDefault(r =>
            r.OutboxId.Equals(settings.OutboxId, StringComparison.OrdinalIgnoreCase));

        if (record is null)
        {
            AnsiConsole.MarkupLine(
                $"[red]Outbox entry '[white]{Markup.Escape(settings.OutboxId)}[/]' not found in pending records.[/]");
            return 1;
        }

        if (!settings.Yes)
        {
            var confirmed = AnsiConsole.Confirm(
                $"[red]Abandon[/] outbox entry [white]{Markup.Escape(settings.OutboxId)}[/] (topic: {Markup.Escape(record.Topic ?? "?")}) — it will no longer be dispatched.",
                defaultValue: false);

            if (!confirmed)
            {
                AnsiConsole.MarkupLine("[grey]Aborted.[/]");
                return 0;
            }
        }

        await store.MarkFailedAsync(record.OutboxId, "Manually abandoned via CLI", cancellationToken);

        AnsiConsole.MarkupLine(
            $"[bold grey]↓ Abandoned[/]  [white]{Markup.Escape(settings.OutboxId)}[/]  topic=[grey]{Markup.Escape(record.Topic ?? "?")}[/]");
        return 0;
    }
}
