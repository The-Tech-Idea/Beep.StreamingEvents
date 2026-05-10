using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Purge all messages from a topic (delete + recreate)")]
public sealed class TopicPurgeCommand : AsyncCommand<TopicPurgeCommand.Settings>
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
        var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();

        if (!await storage.TopicExistsAsync(settings.Name, cancellationToken).ConfigureAwait(false))
        {
            AnsiConsole.MarkupLine($"[red]Topic '{Markup.Escape(settings.Name)}' not found.[/]");
            return 1;
        }

        if (!settings.Confirm)
        {
            var ok = AnsiConsole.Confirm(
                $"[yellow]Purge ALL messages from '[cyan]{Markup.Escape(settings.Name)}[/]'? This cannot be undone.[/]",
                defaultValue: false);
            if (!ok)
            {
                AnsiConsole.MarkupLine("[grey]Aborted.[/]");
                return 0;
            }
        }

        StoredTopicMetadata meta = await storage.GetTopicMetadataAsync(settings.Name, cancellationToken).ConfigureAwait(false);

        await AnsiConsole.Status()
            .StartAsync($"Purging topic [cyan]{Markup.Escape(settings.Name)}[/]...", async ctx =>
            {
                ctx.Status("Deleting topic...");
                await storage.DeleteTopicAsync(settings.Name, cancellationToken).ConfigureAwait(false);

                ctx.Status("Recreating empty topic...");
                var config = meta.Config ?? TopicStorageConfig.Default;
                await storage.CreateTopicAsync(settings.Name, meta.PartitionCount, config, cancellationToken).ConfigureAwait(false);
            }).ConfigureAwait(false);

        AnsiConsole.MarkupLine($"[green]✓[/] Topic [cyan]{Markup.Escape(settings.Name)}[/] purged.");
        return 0;
    }
}
