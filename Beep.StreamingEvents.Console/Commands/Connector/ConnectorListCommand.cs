using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Connector;

/// <summary>
/// beep-stream connector list
/// Lists all connectors with status summary.
/// </summary>
internal sealed class ConnectorListCommand : AsyncCommand<ConnectorListCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--format <format>")]
        [Description("Output format: table (default) or json.")]
        public string? Format { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.ListConnectorsAsync().ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        ConnectorTableRenderer.RenderList(result.Value!);
        return 0;
    }
}
