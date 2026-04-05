using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("Export all topics, messages and consumer offsets to a gzip NDJSON backup file")]
internal sealed class StorageBackupCommand : AsyncCommand<StorageBackupCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("-o|--output <PATH>")]
        [Description("Output file path (e.g. backup-2024.beepbak.gz)")]
        public string? Output { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        var storage = PlatformHost.Services.GetRequiredService<TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider>();
        var svc     = PlatformHost.Services.GetRequiredService<StorageBackupService>();

        var outputPath = settings.Output
            ?? Path.Combine(Directory.GetCurrentDirectory(),
               $"beep-backup-{DateTime.UtcNow:yyyyMMdd-HHmmss}.beepbak.gz");

        AnsiConsole.MarkupLine($"Backing up to [cyan]{Markup.Escape(outputPath)}[/]…");
        AnsiConsole.WriteLine();

        var progress = new Progress<string>(msg =>
            AnsiConsole.MarkupLine($"  [dim]{Markup.Escape(msg)}[/]"));

        try
        {
            var stats = await svc.BackupAsync(storage, outputPath, progress, ct);

            AnsiConsole.WriteLine();
            var rule = new Rule("[bold green]Backup Complete[/]");
            AnsiConsole.Write(rule);
            AnsiConsole.MarkupLine($"  Topics   : {stats.TopicCount}");
            AnsiConsole.MarkupLine($"  Messages : {stats.MessageCount:N0}");
            AnsiConsole.MarkupLine($"  Offsets  : {stats.OffsetCount}");
            AnsiConsole.MarkupLine($"  Size     : {FormatBytes(stats.SizeBytes)}");
            AnsiConsole.MarkupLine($"  Elapsed  : {stats.Elapsed:mm\\:ss\\.ff}");
            AnsiConsole.WriteLine();
            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Backup failed: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }

    private static string FormatBytes(long bytes) =>
        bytes switch
        {
            > 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GiB",
            > 1_048_576     => $"{bytes / 1_048_576.0:F1} MiB",
            > 1_024         => $"{bytes / 1_024.0:F1} KiB",
            _               => $"{bytes} B"
        };
}
