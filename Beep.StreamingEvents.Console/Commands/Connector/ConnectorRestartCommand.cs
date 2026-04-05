using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Connector;

/// <summary>beep-stream connector restart &lt;name&gt;</summary>
internal sealed class ConnectorRestartCommand : AsyncCommand<ConnectorRestartCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Connector name.")]
        public string Name { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.RestartConnectorAsync(settings.Name).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Restart failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Connector '{Markup.Escape(settings.Name)}' restarted[/]");
        return 0;
    }
}
