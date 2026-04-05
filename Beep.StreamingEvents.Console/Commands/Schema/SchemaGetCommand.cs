using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;

/// <summary>
/// beep-stream schema get --subject &lt;name&gt; [--version &lt;n&gt;] [--raw]
/// Displays the schema definition for a subject (latest or specific version).
/// </summary>
internal sealed class SchemaGetCommand : AsyncCommand<SchemaGetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<subject>")]
        [Description("Schema subject name.")]
        public string Subject { get; init; } = string.Empty;

        [CommandOption("--version <n>")]
        [Description("Specific version to retrieve. Omit for the latest version.")]
        public int? Version { get; init; }

        [CommandOption("--raw")]
        [Description("Print the raw schema definition without syntax highlighting.")]
        public bool Raw { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var registry = PlatformHost.Services.GetService<ISchemaRegistry>();
        if (registry == null)
        {
            AnsiConsole.MarkupLine("[red]Schema registry is not available.[/]");
            return 1;
        }

        SchemaEntry? entry;
        if (settings.Version.HasValue)
        {
            entry = await registry.GetSchemaByVersionAsync(settings.Subject, settings.Version.Value, cancellationToken);
            if (entry is null)
            {
                AnsiConsole.MarkupLine($"[red]Subject '[white]{Markup.Escape(settings.Subject)}[/]' version {settings.Version.Value} not found.[/]");
                return 1;
            }
        }
        else
        {
            entry = await registry.GetLatestSchemaAsync(settings.Subject, cancellationToken);
            if (entry is null)
            {
                AnsiConsole.MarkupLine($"[red]Subject '[white]{Markup.Escape(settings.Subject)}[/]' not found.[/]");
                return 1;
            }
        }

        if (settings.Raw)
        {
            System.Console.WriteLine(entry.SchemaDefinition);
            return 0;
        }

        SchemaRenderer.Render(entry);
        return 0;
    }
}
