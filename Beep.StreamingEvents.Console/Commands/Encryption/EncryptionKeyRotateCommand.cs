using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Encryption;

/// <summary>beep-stream encryption key rotate &lt;keyId&gt; [--confirm]</summary>
internal sealed class EncryptionKeyRotateCommand : AsyncCommand<EncryptionKeyRotateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<keyId>")]
        [Description("Key identifier to rotate.")]
        public string KeyId { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (!settings.Confirm)
        {
            if (!AnsiConsole.Confirm($"Rotate encryption key [white]{Markup.Escape(settings.KeyId)}[/]?", defaultValue: false))
                return 0;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.RotateEncryptionKeyAsync(settings.KeyId).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Rotate failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Encryption key '{Markup.Escape(settings.KeyId)}' rotated[/]");
        return 0;
    }
}
