using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Encryption;

/// <summary>beep-stream encryption topic set &lt;topic&gt; --key &lt;keyId&gt; [--algorithm ...] [--disable]</summary>
internal sealed class EncryptionTopicSetCommand : AsyncCommand<EncryptionTopicSetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<topic>")]
        [Description("Topic name.")]
        public string Topic { get; init; } = string.Empty;

        [CommandOption("--key <keyId>")]
        [Description("Encryption key ID.")]
        public string KeyId { get; init; } = string.Empty;

        [CommandOption("--algorithm <algo>")]
        [Description("Algorithm (default: AES-256-GCM).")]
        public string Algorithm { get; init; } = "AES-256-GCM";

        [CommandOption("--disable")]
        [Description("Disable encryption on this topic.")]
        public bool Disable { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var config = new TopicEncryptionConfig
        {
            Enabled   = !settings.Disable,
            KeyId     = settings.KeyId,
            Algorithm = settings.Algorithm
        };

        var result = await admin.SetTopicEncryptionConfigAsync(settings.Topic, config).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Set failed")}");
            return 1;
        }

        var verb = settings.Disable ? "disabled" : "enabled";
        AnsiConsole.MarkupLine($"[green]✓ Encryption {verb} on topic '{Markup.Escape(settings.Topic)}'[/]  (key: {Markup.Escape(settings.KeyId)}, algo: {Markup.Escape(settings.Algorithm)})");
        return 0;
    }
}
