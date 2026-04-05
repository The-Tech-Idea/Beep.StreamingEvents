using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Encryption;

/// <summary>beep-stream encryption key generate &lt;keyId&gt;</summary>
internal sealed class EncryptionKeyGenerateCommand : AsyncCommand<EncryptionKeyGenerateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<keyId>")]
        [Description("Key identifier to generate.")]
        public string KeyId { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.GenerateEncryptionKeyAsync(settings.KeyId).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Generate failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Encryption key '{Markup.Escape(settings.KeyId)}' generated[/]");
        return 0;
    }
}
