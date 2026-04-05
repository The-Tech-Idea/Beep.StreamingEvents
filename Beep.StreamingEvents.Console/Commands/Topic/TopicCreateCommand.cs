using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Create a new topic")]
public sealed class TopicCreateCommand : AsyncCommand<TopicCreateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Topic name")]
        public string Name { get; set; } = string.Empty;

        [CommandOption("-p|--partitions")]
        [Description("Number of partitions (default: 1)")]
        public int Partitions { get; set; } = 1;

        [CommandOption("-r|--replication")]
        [Description("Replication factor (default: 1)")]
        public int Replication { get; set; } = 1;

        [CommandOption("--retention-ms")]
        [Description("Retention in milliseconds (omit for infinite)")]
        public long? RetentionMs { get; set; }

        [CommandOption("--compacted")]
        [Description("Enable log compaction")]
        public bool Compacted { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var vm = new TopicCreateViewModel
        {
            TopicName         = settings.Name,
            PartitionCount    = settings.Partitions,
            ReplicationFactor = settings.Replication,
            RetentionMs       = settings.RetentionMs,
            IsCompacted       = settings.Compacted,
        };

        OperationResult<TopicSummaryDto>? result = null;

        await AnsiConsole.Status()
            .StartAsync($"Creating topic [cyan]{settings.Name}[/]...", async ctx =>
            {
                result = await admin.CreateTopicAsync(vm, cancellationToken);
            });

        if (result is null || !result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Failed: {Markup.Escape(result?.ErrorMessage ?? "Unknown error")}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓[/] Topic [cyan]{settings.Name}[/] created " +
                               $"(partitions={settings.Partitions}, replication={settings.Replication}).");
        return 0;
    }
}
