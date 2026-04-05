using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ObjectStore;

/// <summary>beep-stream object bucket create --name ... [--chunk-size ...] [--max-size ...]</summary>
internal sealed class ObjectBucketCreateCommand : AsyncCommand<ObjectBucketCreateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--name <name>")]
        [Description("Object bucket name.")]
        public string BucketName { get; init; } = string.Empty;

        [CommandOption("--chunk-size <bytes>")]
        [Description("Default chunk size in bytes (default: 131072).")]
        public int ChunkSize { get; init; } = 128 * 1024;

        [CommandOption("--max-size <bytes>")]
        [Description("Max object size in bytes (optional).")]
        public long? MaxSize { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.BucketName))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --name is required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new CreateObjectBucketViewModel
        {
            BucketName             = settings.BucketName,
            DefaultChunkSizeBytes  = settings.ChunkSize,
            MaxObjectSizeBytes     = settings.MaxSize
        };

        var result = await admin.CreateObjectBucketAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Create failed")}");
            return 1;
        }

        var b = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ Object bucket '{Markup.Escape(b.BucketName)}' created[/]  (chunk: {b.DefaultChunkSizeBytes} B)");
        return 0;
    }
}
