using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Geo;

/// <summary>beep-stream geo cluster remove &lt;clusterId&gt; [--confirm]</summary>
internal sealed class GeoClusterRemoveCommand : AsyncCommand<GeoClusterRemoveCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<clusterId>")]
        [Description("Cluster identifier to remove.")]
        public string ClusterId { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (!settings.Confirm)
        {
            if (!AnsiConsole.Confirm($"Remove remote cluster [white]{Markup.Escape(settings.ClusterId)}[/]?", defaultValue: false))
                return 0;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.RemoveClusterAsync(settings.ClusterId).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Remove failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Remote cluster '{Markup.Escape(settings.ClusterId)}' removed[/]");
        return 0;
    }
}
