using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.RateLimit;

/// <summary>beep-stream ratelimit set --client ... [--topic ...] [--msg-sec ...] [--bytes-sec ...] [--burst ...] [--window ...]</summary>
internal sealed class RateLimitSetCommand : AsyncCommand<RateLimitSetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--client <id>")]
        [Description("Client identifier.")]
        public string ClientId { get; init; } = string.Empty;

        [CommandOption("--topic <topic>")]
        [Description("Topic (default: * = all topics).")]
        public string Topic { get; init; } = "*";

        [CommandOption("--msg-sec <count>")]
        [Description("Max messages per second.")]
        public int? MaxMsgSec { get; init; }

        [CommandOption("--bytes-sec <bytes>")]
        [Description("Max bytes per second.")]
        public long? MaxBytesSec { get; init; }

        [CommandOption("--burst <multiplier>")]
        [Description("Burst multiplier (default: 1.5).")]
        public double Burst { get; init; } = 1.5;

        [CommandOption("--window <seconds>")]
        [Description("Window size in seconds (default: 1).")]
        public int Window { get; init; } = 1;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ClientId))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --client is required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new SetRateLimitViewModel
        {
            ClientId             = settings.ClientId,
            Topic                = settings.Topic,
            MaxMessagesPerSecond = settings.MaxMsgSec,
            MaxBytesPerSecond    = settings.MaxBytesSec,
            BurstMultiplier      = settings.Burst,
            WindowSizeSeconds    = settings.Window
        };

        var result = await admin.SetRateLimitAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Set failed")}");
            return 1;
        }

        var r = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ Rate limit set[/] for client '{Markup.Escape(r.ClientId)}' topic '{Markup.Escape(r.Topic)}'");
        return 0;
    }
}
