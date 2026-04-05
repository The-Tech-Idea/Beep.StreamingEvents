using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Kv;

/// <summary>beep-stream kv put &lt;bucket&gt; &lt;key&gt; &lt;value&gt;</summary>
internal sealed class KvPutCommand : AsyncCommand<KvPutCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<bucket>")]
        [Description("KV bucket name.")]
        public string Bucket { get; init; } = string.Empty;

        [CommandArgument(1, "<key>")]
        [Description("Key to set.")]
        public string Key { get; init; } = string.Empty;

        [CommandArgument(2, "<value>")]
        [Description("Value to store.")]
        public string Value { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.KvPutAsync(settings.Bucket, settings.Key, settings.Value).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Put failed")}");
            return 1;
        }

        var e = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ Key '{Markup.Escape(e.Key)}' set[/] in '{Markup.Escape(e.Bucket)}'  (rev {e.Revision})");
        return 0;
    }
}
