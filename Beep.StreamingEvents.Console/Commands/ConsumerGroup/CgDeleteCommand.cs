using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;

/// <summary>
/// beep-stream cg delete &lt;group&gt; [--confirm]
/// Deletes a consumer group and all its committed offsets.
/// </summary>
internal sealed class CgDeleteCommand : AsyncCommand<CgDeleteCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<group>")]
        [Description("Consumer group ID to delete.")]
        public string Group { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip the interactive confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Group))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] <group> is required.");
            return 1;
        }

        if (!settings.Confirm)
        {
            var ok = AnsiConsole.Confirm(
                $"[yellow]Delete consumer group[/] [bold]{Markup.Escape(settings.Group)}[/][yellow]?[/]",
                defaultValue: false);
            if (!ok)
            {
                AnsiConsole.MarkupLine("[grey]Aborted.[/]");
                return 0;
            }
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.DeleteConsumerGroupAsync(settings.Group, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Deleted consumer group [bold]{Markup.Escape(settings.Group)}[/].");
        return 0;
    }
}
