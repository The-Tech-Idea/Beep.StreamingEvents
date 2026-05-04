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
        [Description("Number of partitions (omit to use the cluster default)")]
        public int Partitions { get; set; }

        [CommandOption("-r|--replication")]
        [Description("Replication factor (omit to use the cluster default)")]
        public int Replication { get; set; }

        [CommandOption("--retention-ms")]
        [Description("Retention in milliseconds (omit to use the cluster default, -1 for infinite)")]
        public long? RetentionMs { get; set; }

        [CommandOption("--compacted")]
        [Description("Override cleanup policy to compact (omit to use the cluster default)")]
        public bool Compacted { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var vm = new TopicCreateViewModel
        {
            TopicName         = settings.Name,
            PartitionCount    = settings.Partitions > 0 ? settings.Partitions : null,
            ReplicationFactor = settings.Replication > 0 ? settings.Replication : null,
            RetentionMs       = settings.RetentionMs,
            IsCompacted       = settings.Compacted ? true : null,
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
                               $"(partitions={result.Value!.PartitionCount}, replication={result.Value.ReplicationFactor}).");
        return 0;
    }
}
