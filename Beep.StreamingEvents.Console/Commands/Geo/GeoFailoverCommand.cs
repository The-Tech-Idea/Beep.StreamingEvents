using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Geo;

/// <summary>beep-stream geo failover &lt;policyName&gt; [--confirm]</summary>
internal sealed class GeoFailoverCommand : AsyncCommand<GeoFailoverCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<policyName>")]
        [Description("Replication policy to failover.")]
        public string PolicyName { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (!settings.Confirm)
        {
            if (!AnsiConsole.Confirm(
                $"Trigger failover for policy [white]{Markup.Escape(settings.PolicyName)}[/]?",
                defaultValue: false))
                return 0;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.TriggerFailoverAsync(settings.PolicyName).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Failover failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Failover initiated:[/] policy '{Markup.Escape(settings.PolicyName)}'");
        return 0;
    }
}
