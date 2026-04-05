using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Saga;

/// <summary>
/// beep-stream saga cancel &lt;sagaId&gt; [--yes]
/// Triggers compensation for a saga instance. Requires confirmation unless --yes is passed.
/// </summary>
internal sealed class SagaCancelCommand : AsyncCommand<SagaCancelCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<sagaId>")]
        [Description("The saga instance ID to cancel.")]
        public string SagaId { get; init; } = string.Empty;

        [CommandOption("--yes")]
        [Description("Skip the confirmation prompt.")]
        public bool Yes { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        if (!settings.Yes)
        {
            var confirmed = AnsiConsole.Confirm(
                $"Cancel saga [white]{Markup.Escape(settings.SagaId)}[/]?",
                defaultValue: false);
            if (!confirmed)
            {
                AnsiConsole.MarkupLine("[grey]Aborted.[/]");
                return 0;
            }
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var result = await admin.CompensateSagaAsync(settings.SagaId, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Compensation failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine(
            $"[bold yellow]↩ Cancellation initiated[/]  [white]{Markup.Escape(settings.SagaId)}[/] → {SagaListCommand.StatusBadge("Compensating")}");
        return 0;
    }
}
