using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Show partition offsets and consumer group lag for a topic")]
public sealed class TopicOffsetsCommand : AsyncCommand<TopicOffsetsCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Topic name")]
        public string Name { get; set; } = string.Empty;

        [CommandOption("-g|--group")]
        [Description("Consumer group ID to include committed offsets/lag")]
        public string? Group { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();

        if (!await storage.TopicExistsAsync(settings.Name, cancellationToken))
        {
            AnsiConsole.MarkupLine($"[red]Topic '{Markup.Escape(settings.Name)}' not found.[/]");
            return 1;
        }

        StoredTopicMetadata? meta = null;
        IReadOnlyList<ConsumerGroupOffsetInfo>? groupOffsets = null;

        await AnsiConsole.Status()
            .StartAsync("Fetching offsets...", async ctx =>
            {
                meta = await storage.GetTopicMetadataAsync(settings.Name, cancellationToken);

                if (settings.Group is not null)
                {
                    groupOffsets = await storage.ListConsumerGroupOffsetsAsync(
                        settings.Group, cancellationToken);
                }
            });

        AnsiConsole.Write(TopicTableRenderer.BuildOffsetTable(meta!, groupOffsets, settings.Group));
        return 0;
    }
}
