using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Function;

/// <summary>beep-stream function start &lt;name&gt;</summary>
internal sealed class FunctionStartCommand : AsyncCommand<FunctionStartCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Function name.")]
        public string Name { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.StartFunctionAsync(settings.Name).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Start failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Function '{Markup.Escape(settings.Name)}' started[/]");
        return 0;
    }
}
