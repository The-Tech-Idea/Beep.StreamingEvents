using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ObjectStore;

/// <summary>beep-stream object bucket delete &lt;bucketName&gt; [--confirm]</summary>
internal sealed class ObjectBucketDeleteCommand : AsyncCommand<ObjectBucketDeleteCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<bucketName>")]
        [Description("Object bucket name to delete.")]
        public string BucketName { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (!settings.Confirm)
        {
            if (!AnsiConsole.Confirm($"Delete object bucket [white]{Markup.Escape(settings.BucketName)}[/]?", defaultValue: false))
                return 0;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.DeleteObjectBucketAsync(settings.BucketName).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Delete failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Object bucket '{Markup.Escape(settings.BucketName)}' deleted[/]");
        return 0;
    }
}
