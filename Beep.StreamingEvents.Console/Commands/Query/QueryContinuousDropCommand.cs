using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Query;

/// <summary>beep-stream query continuous drop &lt;name&gt; [--confirm]</summary>
internal sealed class QueryContinuousDropCommand : AsyncCommand<QueryContinuousDropCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Continuous query name.")]
        public string Name { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (!settings.Confirm)
        {
            if (!AnsiConsole.Confirm($"Drop continuous query [white]{Markup.Escape(settings.Name)}[/]?", defaultValue: false))
                return 0;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.DropContinuousQueryAsync(settings.Name).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Drop failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Continuous query '{Markup.Escape(settings.Name)}' dropped[/]");
        return 0;
    }
}
