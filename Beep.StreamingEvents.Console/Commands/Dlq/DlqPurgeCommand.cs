using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Dlq;

/// <summary>
/// beep-stream dlq purge &lt;dlq-topic&gt; [--confirm]
/// Delete all messages from a DLQ topic.
/// </summary>
internal sealed class DlqPurgeCommand : AsyncCommand<DlqPurgeCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<dlq-topic>")]
        [Description("The DLQ topic to purge (e.g. payments.dlq).")]
        public string DlqTopic { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip the interactive confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.DlqTopic))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] <dlq-topic> is required.");
            return 1;
        }

        if (!settings.Confirm)
        {
            AnsiConsole.MarkupLine(
                $"[yellow]WARNING:[/] About to purge all messages from " +
                $"[cyan]{Markup.Escape(settings.DlqTopic)}[/]. This cannot be undone.");

            var answer = AnsiConsole.Prompt(
                new TextPrompt<string>("[bold]Type the topic name to confirm:[/]"));

            if (!answer.Equals(settings.DlqTopic, StringComparison.Ordinal))
            {
                AnsiConsole.MarkupLine("[grey]Purge cancelled.[/]");
                return 0;
            }
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        int purged = 0;
        await AnsiConsole.Status()
            .StartAsync(
                $"Purging {settings.DlqTopic}…",
                async _ =>
                {
                    var r = await admin.PurgeDlqAsync(settings.DlqTopic, cancellationToken)
                        .ConfigureAwait(false);
                    if (r.IsSuccess)
                        purged = r.Value;
                    else
                        AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(r.ErrorMessage ?? "Purge failed")}");
                })
            .ConfigureAwait(false);

        AnsiConsole.MarkupLine(
            $"[green]Purged {purged} message(s) from [bold]{Markup.Escape(settings.DlqTopic)}[/].[/]");
        return 0;
    }
}
