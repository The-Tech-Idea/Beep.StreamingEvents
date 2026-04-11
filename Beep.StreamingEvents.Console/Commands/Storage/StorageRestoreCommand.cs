using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("Import topics, messages and consumer offsets from a gzip NDJSON backup file")]
internal sealed class StorageRestoreCommand : AsyncCommand<StorageRestoreCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("-i|--input <PATH>")]
        [Description("Backup file to restore from (.beepbak.gz)")]
        public string? Input { get; init; }

        [CommandOption("--topics <LIST>")]
        [Description("Comma-separated list of topics to restore (default: all)")]
        public string? Topics { get; init; }

        [CommandOption("--dry-run")]
        [Description("Show what would be restored without writing to storage")]
        [DefaultValue(false)]
        public bool DryRun { get; init; }

        [CommandOption("--overwrite")]
        [Description("Delete and recreate existing topics before restoring")]
        [DefaultValue(false)]
        public bool Overwrite { get; init; }

        [CommandOption("--confirm")]
        [Description("Confirm destructive restore (required unless --dry-run)")]
        [DefaultValue(false)]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(settings.Input))
        {
            AnsiConsole.MarkupLine("[red]--input is required[/]");
            return 1;
        }

        if (!settings.DryRun && !settings.Confirm)
        {
            AnsiConsole.MarkupLine("[yellow]⚠  Restore will overwrite data in the active storage backend.[/]");
            AnsiConsole.MarkupLine("   Add [cyan]--confirm[/] to proceed, or [cyan]--dry-run[/] to preview.");
            return 1;
        }

        var storage = PlatformHost.Services.GetRequiredService<TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider>();
        var facade  = PlatformHost.Services.GetRequiredService<IStorageOperationsFacade>();

        IReadOnlyList<string>? topicFilter = null;
        if (!string.IsNullOrEmpty(settings.Topics))
            topicFilter = settings.Topics.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        AnsiConsole.MarkupLine($"Restoring from [cyan]{Markup.Escape(settings.Input)}[/]" +
                               (settings.DryRun ? " [yellow](dry-run)[/]" : "") + "…");
        AnsiConsole.WriteLine();

        var progress = new CallbackProgress<OperatorProgressUpdate>(update =>
            AnsiConsole.MarkupLine($"  [dim]{Markup.Escape(update.Message)}[/]"));

        var result = await facade.RestoreAsync(
            new StorageRestoreRequest(
                storage,
                settings.Input,
                settings.DryRun,
                settings.Overwrite,
                topicFilter),
            progress,
            ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            OperatorActionRenderer.RenderFailure(result, "Restore failed.");
            return 1;
        }

        var stats = result.Value!;
        AnsiConsole.WriteLine();
        var rule = new Rule(stats.DryRun ? "[bold yellow]Dry Run Complete[/]" : "[bold green]Restore Complete[/]");
        AnsiConsole.Write(rule);
        AnsiConsole.MarkupLine($"  Topics   : {stats.TopicsRestored}");
        AnsiConsole.MarkupLine($"  Messages : {stats.MessagesRestored:N0}");
        AnsiConsole.MarkupLine($"  Offsets  : {stats.OffsetsRestored}");
        AnsiConsole.MarkupLine($"  Elapsed  : {stats.Elapsed:mm\\:ss\\.ff}");
        if (stats.DryRun)
            AnsiConsole.MarkupLine("[yellow]No data was written (dry-run)[/]");
        OperatorActionRenderer.RenderWarnings(result);
        AnsiConsole.WriteLine();
        return 0;
    }
}
