using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Kv;

/// <summary>beep-stream kv get &lt;bucket&gt; &lt;key&gt;</summary>
internal sealed class KvGetCommand : AsyncCommand<KvGetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<bucket>")]
        [Description("KV bucket name.")]
        public string Bucket { get; init; } = string.Empty;

        [CommandArgument(1, "<key>")]
        [Description("Key to retrieve.")]
        public string Key { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.KvGetAsync(settings.Bucket, settings.Key).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Key not found")}");
            return 1;
        }

        var e = result.Value!;
        AnsiConsole.MarkupLine($"[bold]Bucket:[/]   {Markup.Escape(e.Bucket)}");
        AnsiConsole.MarkupLine($"[bold]Key:[/]      {Markup.Escape(e.Key)}");
        AnsiConsole.MarkupLine($"[bold]Revision:[/] {e.Revision}");
        AnsiConsole.MarkupLine($"[bold]Value:[/]    {Markup.Escape(e.Value ?? "(null)")}");
        return 0;
    }
}
