using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.RateLimit;

/// <summary>beep-stream ratelimit get &lt;clientId&gt; [--topic ...]</summary>
internal sealed class RateLimitGetCommand : AsyncCommand<RateLimitGetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<clientId>")]
        [Description("Client identifier.")]
        public string ClientId { get; init; } = string.Empty;

        [CommandOption("--topic <topic>")]
        [Description("Topic filter (default: * = all topics).")]
        public string Topic { get; init; } = "*";
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.GetRateLimitAsync(settings.ClientId, settings.Topic).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Not found")}");
            return 1;
        }

        RateLimitRenderer.RenderDetail(result.Value!);
        return 0;
    }
}
