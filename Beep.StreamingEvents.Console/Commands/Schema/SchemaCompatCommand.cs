using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;

/// <summary>
/// beep-stream schema compat --subject &lt;name&gt; --file &lt;path&gt; [--mode &lt;mode&gt;]
/// Checks whether a new schema definition is compatible with the registered history.
/// </summary>
internal sealed class SchemaCompatCommand : AsyncCommand<SchemaCompatCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<subject>")]
        [Description("Schema subject to check against.")]
        public string Subject { get; init; } = string.Empty;

        [CommandOption("--file <path>")]
        [Description("Path to the candidate schema file.")]
        public string? FilePath { get; init; }

        [CommandOption("--mode <mode>")]
        [Description("Compatibility mode override: None, Backward, Forward, Full, BackwardTransitive, ForwardTransitive, FullTransitive.")]
        public string? Mode { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var registry = PlatformHost.Services.GetService<ISchemaRegistry>();
        var catalog  = PlatformHost.Services.GetService<SchemaSubjectCatalog>();

        if (registry == null || catalog == null)
        {
            AnsiConsole.MarkupLine("[red]Schema registry services are not available.[/]");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(settings.FilePath))
        {
            AnsiConsole.MarkupLine("[red]--file <path> is required.[/]");
            return 1;
        }
        if (!File.Exists(settings.FilePath))
        {
            AnsiConsole.MarkupLine($"[red]File not found: {Markup.Escape(settings.FilePath)}[/]");
            return 1;
        }

        var schemaText = await File.ReadAllTextAsync(settings.FilePath, cancellationToken);

        // ── Resolve compatibility mode ────────────────────────────────────────
        SchemaRegistryCompatibilityMode mode;
        if (!string.IsNullOrWhiteSpace(settings.Mode))
        {
            if (!Enum.TryParse<SchemaRegistryCompatibilityMode>(settings.Mode, true, out mode))
            {
                AnsiConsole.MarkupLine($"[red]Unknown mode '{settings.Mode}'. Valid values: None, Backward, Forward, Full, BackwardTransitive, ForwardTransitive, FullTransitive.[/]");
                return 1;
            }
        }
        else
        {
            mode = catalog.GetMode(settings.Subject);
        }

        AnsiConsole.MarkupLine(
            $"[grey]Checking compatibility for[/] [white]{Markup.Escape(settings.Subject)}[/]  mode=[cyan]{mode}[/]");

        var result = await registry.CheckCompatibilityAsync(settings.Subject, schemaText, mode, cancellationToken);
        SchemaRenderer.RenderCompatResult(result, settings.Subject);

        return result.IsCompatible ? 0 : 1;
    }
}
