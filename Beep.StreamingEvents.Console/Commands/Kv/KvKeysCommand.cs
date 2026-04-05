using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Kv;

/// <summary>beep-stream kv keys &lt;bucket&gt;</summary>
internal sealed class KvKeysCommand : AsyncCommand<KvKeysCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<bucket>")]
        [Description("KV bucket name.")]
        public string Bucket { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.KvListKeysAsync(settings.Bucket).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var keys = result.Value!;
        if (keys.Count == 0)
        {
            AnsiConsole.MarkupLine($"[grey]No keys in bucket '{Markup.Escape(settings.Bucket)}'.[/]");
            return 0;
        }

        foreach (var k in keys)
            AnsiConsole.MarkupLine($"  {Markup.Escape(k)}");

        AnsiConsole.MarkupLine($"[grey]Total: {keys.Count}[/]");
        return 0;
    }
}
