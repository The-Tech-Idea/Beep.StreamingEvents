using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Models;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Export all topics to a YAML or JSON definition file")]
public sealed class TopicExportCommand : AsyncCommand<TopicExportCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("-o|--output")]
        [Description("Output file path; omit to print to stdout")]
        public string? Output { get; set; }

        [CommandOption("--format")]
        [Description("Output format: yaml (default) or json")]
        public string Format { get; set; } = "yaml";
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();

        IReadOnlyList<string> names = Array.Empty<string>();
        var def = new TopicDefinitionFile();

        await AnsiConsole.Status()
            .StartAsync("Exporting topics...", async ctx =>
            {
                names = await storage.ListTopicsAsync(cancellationToken);
                foreach (var name in names)
                {
                    try
                    {
                        var meta = await storage.GetTopicMetadataAsync(name, cancellationToken);
                        def.Topics.Add(TopicFileEntry.FromMetadata(meta));
                    }
                    catch { /* skip unreadable topics */ }
                }
            });

        var formatted = settings.Format.Equals("json", StringComparison.OrdinalIgnoreCase)
            ? def.ToJson()
            : def.ToYaml();

        if (settings.Output is not null)
        {
            await File.WriteAllTextAsync(settings.Output, formatted, cancellationToken);
            AnsiConsole.MarkupLine(
                $"[green]✓[/] Exported {def.Topics.Count} topic(s) to [cyan]{Markup.Escape(settings.Output)}[/].");
        }
        else
        {
            AnsiConsole.WriteLine(formatted);
        }

        return 0;
    }
}
