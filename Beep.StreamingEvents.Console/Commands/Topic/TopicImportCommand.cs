using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Models;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Import topics from a YAML or JSON definition file")]
public sealed class TopicImportCommand : AsyncCommand<TopicImportCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "[file]")]
        [Description("Path to the topic definition file (YAML or JSON); omit to read from stdin")]
        public string? File { get; set; }

        [CommandOption("--stdin")]
        [Description("Read definition from stdin (overrides file argument)")]
        public bool Stdin { get; set; }

        [CommandOption("--overwrite")]
        [Description("Recreate topics that already exist with the imported configuration")]
        public bool Overwrite { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        // ── Load definition ───────────────────────────────────────────────────
        TopicDefinitionFile def;
        try
        {
            if (settings.Stdin || settings.File is null)
            {
                var text = await System.Console.In.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
                def = text.TrimStart().StartsWith("{")
                    ? TopicDefinitionFile.FromJson(text)
                    : TopicDefinitionFile.FromYaml(text);
            }
            else
            {
                def = TopicDefinitionFile.FromFile(settings.File);
            }
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Failed to load definition file: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }

        if (def.Topics.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No topics found in definition.[/]");
            return 0;
        }

        var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();
        int created = 0, skipped = 0, failed = 0;

        await AnsiConsole.Progress()
            .StartAsync(async ctx =>
            {
                var task = ctx.AddTask("Importing topics", maxValue: def.Topics.Count);

                foreach (var entry in def.Topics)
                {
                    try
                    {
                        var exists = await storage.TopicExistsAsync(entry.Name, cancellationToken).ConfigureAwait(false);
                        if (exists && !settings.Overwrite)
                        {
                            skipped++;
                        }
                        else
                        {
                            if (exists)
                                await storage.DeleteTopicAsync(entry.Name, cancellationToken).ConfigureAwait(false);

                            await storage.CreateTopicAsync(
                                entry.Name,
                                entry.Partitions,
                                entry.ToStorageConfig(),
                                cancellationToken).ConfigureAwait(false);
                            created++;
                        }
                    }
                    catch (Exception ex)
                    {
                        AnsiConsole.MarkupLine($"  [red]✗[/] {Markup.Escape(entry.Name)}: {Markup.Escape(ex.Message)}");
                        failed++;
                    }

                    task.Increment(1);
                }
            }).ConfigureAwait(false);

        AnsiConsole.MarkupLine(
            $"\n[green]✓[/] Import complete — created: {created}, skipped: {skipped}, failed: {failed}");
        return failed > 0 ? 1 : 0;
    }
}
