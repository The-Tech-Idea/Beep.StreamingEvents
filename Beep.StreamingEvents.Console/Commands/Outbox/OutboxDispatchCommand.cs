using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Outbox;

/// <summary>
/// beep-stream outbox dispatch [--limit &lt;n&gt;]
/// Forces immediate dispatch of pending outbox entries (marks them as dispatched).
/// In the CLI context this simulates dispatch; in production the OutboxDispatcherService
/// would forward to the broker. Use this command to unblock stuck pending entries during dev.
/// </summary>
internal sealed class OutboxDispatchCommand : AsyncCommand<OutboxDispatchCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--limit <n>")]
        [Description("Maximum number of pending records to dispatch in this run (default: 100).")]
        public int Limit { get; init; } = 100;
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

        var pending = await store.FetchPendingAsync(Math.Max(1, settings.Limit), cancellationToken);

        if (pending.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]✔ No pending outbox entries.[/]");
            return 0;
        }

        AnsiConsole.MarkupLine($"[grey]Dispatching {pending.Count} outbox entr{(pending.Count == 1 ? "y" : "ies")}…[/]");

        int succeeded = 0;
        int failed    = 0;
        var failedIds = new List<string>();

        await AnsiConsole.Progress()
            .Columns(
                new TaskDescriptionColumn(),
                new ProgressBarColumn(),
                new PercentageColumn(),
                new SpinnerColumn())
            .StartAsync(async ctx =>
            {
                var task = ctx.AddTask("Dispatching", maxValue: pending.Count);

                foreach (var record in pending)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        await store.MarkDispatchedAsync(record.OutboxId, cancellationToken);
                        succeeded++;
                    }
                    catch (Exception ex)
                    {
                        await store.MarkFailedAsync(record.OutboxId, ex.Message, cancellationToken);
                        failedIds.Add(record.OutboxId);
                        failed++;
                    }
                    finally
                    {
                        task.Increment(1);
                    }
                }
            });

        OutboxProgressRenderer.RenderDispatchSummary(succeeded, failed, failedIds);
        return failed > 0 ? 1 : 0;
    }
}
