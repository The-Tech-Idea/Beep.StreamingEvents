using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Connector;

/// <summary>
/// beep-stream connector delete &lt;name&gt; [--confirm]
/// Removes a connector.
/// </summary>
internal sealed class ConnectorDeleteCommand : AsyncCommand<ConnectorDeleteCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Connector name.")]
        public string Name { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (!settings.Confirm)
        {
            if (!AnsiConsole.Confirm($"Delete connector [white]{Markup.Escape(settings.Name)}[/]?", defaultValue: false))
                return 0;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.DeleteConnectorAsync(settings.Name).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Delete failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Connector '{Markup.Escape(settings.Name)}' deleted[/]");
        return 0;
    }
}
