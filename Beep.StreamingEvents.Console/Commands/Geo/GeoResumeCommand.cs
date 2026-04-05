using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Geo;

/// <summary>beep-stream geo resume &lt;policyName&gt;</summary>
internal sealed class GeoResumeCommand : AsyncCommand<GeoResumeCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<policyName>")]
        [Description("Replication policy name to resume.")]
        public string PolicyName { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.ResumeReplicationAsync(settings.PolicyName).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Resume failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Replication for '{Markup.Escape(settings.PolicyName)}' resumed[/]");
        return 0;
    }
}
