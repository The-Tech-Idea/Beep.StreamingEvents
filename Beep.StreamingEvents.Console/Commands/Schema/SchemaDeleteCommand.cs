using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;

/// <summary>
/// beep-stream schema delete &lt;subject&gt; [--yes]
/// Deletes all versions of a schema subject.
/// </summary>
internal sealed class SchemaDeleteCommand : AsyncCommand<SchemaDeleteCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<subject>")]
        [Description("Schema subject to delete.")]
        public string Subject { get; init; } = string.Empty;

        [CommandOption("--yes")]
        [Description("Skip the confirmation prompt.")]
        public bool Yes { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Subject))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] <subject> is required.");
            return 1;
        }

        if (!settings.Yes)
        {
            var confirmed = AnsiConsole.Confirm(
                $"[red]Delete all versions of subject[/] [white]{Markup.Escape(settings.Subject)}[/]?",
                defaultValue: false);

            if (!confirmed)
            {
                AnsiConsole.MarkupLine("[grey]Aborted.[/]");
                return 0;
            }
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.DeleteSchemaAsync(settings.Subject, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✔[/] Deleted schema [white]{Markup.Escape(settings.Subject)}[/].");
        return 0;
    }
}
