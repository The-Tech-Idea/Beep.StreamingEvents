using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.RateLimit;

/// <summary>beep-stream ratelimit remove &lt;clientId&gt; [--topic ...]</summary>
internal sealed class RateLimitRemoveCommand : AsyncCommand<RateLimitRemoveCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<clientId>")]
        [Description("Client identifier.")]
        public string ClientId { get; init; } = string.Empty;

        [CommandOption("--topic <topic>")]
        [Description("Topic (default: * = all topics).")]
        public string Topic { get; init; } = "*";
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.RemoveRateLimitAsync(settings.ClientId, settings.Topic).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Remove failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Rate limit removed[/] for client '{Markup.Escape(settings.ClientId)}' topic '{Markup.Escape(settings.Topic)}'");
        return 0;
    }
}
