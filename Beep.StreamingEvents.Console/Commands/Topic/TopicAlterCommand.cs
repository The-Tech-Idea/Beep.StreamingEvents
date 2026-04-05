using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Alter topic configuration (retention, compaction)")]
public sealed class TopicAlterCommand : AsyncCommand<TopicAlterCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Topic name")]
        public string Name { get; set; } = string.Empty;

        [CommandOption("--retention-ms")]
        [Description("New retention in milliseconds")]
        public long? RetentionMs { get; set; }

        [CommandOption("--compacted")]
        [Description("Enable log compaction")]
        public bool? Compacted { get; set; }

        [CommandOption("--replication")]
        [Description("New replication factor")]
        public int? Replication { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var config = new Dictionary<string, string>();
        if (settings.RetentionMs.HasValue)
            config["retention.ms"] = settings.RetentionMs.Value.ToString();
        if (settings.Compacted.HasValue)
            config["compacted"] = settings.Compacted.Value.ToString().ToLowerInvariant();
        if (settings.Replication.HasValue)
            config["replication.factor"] = settings.Replication.Value.ToString();

        if (config.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No configuration changes specified. Use --retention-ms, --compacted, or --replication.[/]");
            return 1;
        }

        OperationResult<bool>? result = null;
        await AnsiConsole.Status()
            .StartAsync($"Altering topic [cyan]{Markup.Escape(settings.Name)}[/]...", async ctx =>
            {
                result = await admin.UpdateTopicConfigAsync(settings.Name, config, cancellationToken);
            });

        if (result is null || !result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Failed: {Markup.Escape(result?.ErrorMessage ?? "Unknown error")}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓[/] Topic [cyan]{Markup.Escape(settings.Name)}[/] altered.");
        return 0;
    }
}
