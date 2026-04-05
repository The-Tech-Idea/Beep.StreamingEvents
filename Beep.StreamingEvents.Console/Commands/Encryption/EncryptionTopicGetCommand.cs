using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Encryption;

/// <summary>beep-stream encryption topic get &lt;topic&gt;</summary>
internal sealed class EncryptionTopicGetCommand : AsyncCommand<EncryptionTopicGetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<topic>")]
        [Description("Topic name.")]
        public string Topic { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.GetTopicEncryptionConfigAsync(settings.Topic).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Not found")}");
            return 1;
        }

        EncryptionRenderer.RenderTopicConfig(settings.Topic, result.Value!);
        return 0;
    }
}
