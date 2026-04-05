using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Delete a topic")]
public sealed class TopicDeleteCommand : AsyncCommand<TopicDeleteCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Topic name")]
        public string Name { get; set; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip interactive confirmation prompt")]
        public bool Confirm { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        if (!settings.Confirm)
        {
            var ok = AnsiConsole.Confirm(
                $"[yellow]Delete topic '[cyan]{Markup.Escape(settings.Name)}[/]'? This cannot be undone.[/]",
                defaultValue: false);
            if (!ok)
            {
                AnsiConsole.MarkupLine("[grey]Aborted.[/]");
                return 0;
            }
        }

        OperationResult<bool>? result = null;

        await AnsiConsole.Status()
            .StartAsync($"Deleting topic [cyan]{Markup.Escape(settings.Name)}[/]...", async ctx =>
            {
                result = await admin.DeleteTopicAsync(settings.Name, cancellationToken);
            });

        if (result is null || !result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Failed: {Markup.Escape(result?.ErrorMessage ?? "Unknown error")}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓[/] Topic [cyan]{Markup.Escape(settings.Name)}[/] deleted.");
        return 0;
    }
}
