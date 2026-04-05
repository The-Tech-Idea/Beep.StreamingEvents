using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Connector;

/// <summary>beep-stream connector types — list available connector types.</summary>
internal sealed class ConnectorTypesCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.GetConnectorTypesAsync().ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var types = result.Value!;
        if (types.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No connector types available.[/]");
            return 0;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[grey]Name[/]")
            .AddColumn("[grey]Direction[/]")
            .AddColumn("[grey]Description[/]");

        foreach (var t in types)
        {
            table.AddRow(
                $"[white]{Markup.Escape(t.Name)}[/]",
                Markup.Escape(t.Direction),
                Markup.Escape(t.Description ?? "-"));
        }

        AnsiConsole.Write(table);
        return 0;
    }
}
