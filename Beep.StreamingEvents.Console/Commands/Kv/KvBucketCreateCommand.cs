using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Kv;

/// <summary>beep-stream kv bucket create --name ... [--history ...] [--ttl ...] [--max-size ...] [--max-keys ...]</summary>
internal sealed class KvBucketCreateCommand : AsyncCommand<KvBucketCreateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--name <name>")]
        [Description("Bucket name.")]
        public string BucketName { get; init; } = string.Empty;

        [CommandOption("--history <count>")]
        [Description("Max history per key (default: 1).")]
        public int MaxHistory { get; init; } = 1;

        [CommandOption("--ttl <seconds>")]
        [Description("TTL in seconds (optional).")]
        public double? Ttl { get; init; }

        [CommandOption("--max-size <bytes>")]
        [Description("Max bucket size in bytes (optional).")]
        public long? MaxSize { get; init; }

        [CommandOption("--max-keys <count>")]
        [Description("Max number of keys (optional).")]
        public int? MaxKeys { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.BucketName))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --name is required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new CreateKvBucketViewModel
        {
            BucketName        = settings.BucketName,
            MaxHistoryPerKey  = settings.MaxHistory,
            TtlSeconds        = settings.Ttl,
            MaxBucketSizeBytes = settings.MaxSize,
            MaxKeys           = settings.MaxKeys
        };

        var result = await admin.CreateKvBucketAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Create failed")}");
            return 1;
        }

        var b = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ KV bucket '{Markup.Escape(b.BucketName)}' created[/]  (history: {b.MaxHistoryPerKey})");
        return 0;
    }
}
