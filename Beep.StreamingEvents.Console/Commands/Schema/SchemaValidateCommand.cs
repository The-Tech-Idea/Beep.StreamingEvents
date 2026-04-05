using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;

/// <summary>
/// beep-stream schema validate --subject &lt;name&gt; --payload &lt;json|path&gt;
/// Validates a JSON payload against the latest registered schema for a subject.
/// </summary>
internal sealed class SchemaValidateCommand : AsyncCommand<SchemaValidateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<subject>")]
        [Description("Schema subject to validate against.")]
        public string Subject { get; init; } = string.Empty;

        [CommandOption("--payload <json-or-path>")]
        [Description("Inline JSON payload string, or path to a .json file.")]
        public string? Payload { get; init; }

        [CommandOption("--version <n>")]
        [Description("Validate against a specific schema version instead of latest.")]
        public int? Version { get; init; }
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

        if (string.IsNullOrWhiteSpace(settings.Payload))
        {
            AnsiConsole.MarkupLine("[red]--payload <json-or-path> is required.[/]");
            return 1;
        }

        // ── Resolve payload ───────────────────────────────────────────────────
        string payloadText;
        if (File.Exists(settings.Payload))
            payloadText = await File.ReadAllTextAsync(settings.Payload, cancellationToken);
        else
            payloadText = settings.Payload;

        // ── Resolve schema ────────────────────────────────────────────────────
        SchemaEntry? entry = settings.Version.HasValue
            ? await registry.GetSchemaByVersionAsync(settings.Subject, settings.Version.Value, cancellationToken)
            : await registry.GetLatestSchemaAsync(settings.Subject, cancellationToken);

        if (entry is null)
        {
            AnsiConsole.MarkupLine($"[red]Subject '[white]{Markup.Escape(settings.Subject)}[/]' not found in registry.[/]");
            return 1;
        }

        AnsiConsole.MarkupLine(
            $"[grey]Validating against[/] [white]{Markup.Escape(entry.Subject)}[/] v{entry.Version} ({entry.Format})");

        // ── Validate ──────────────────────────────────────────────────────────
        var result = SchemaValidator.Validate(entry.SchemaDefinition, payloadText, entry.Format);
        SchemaRenderer.RenderValidationResult(result);

        return result.IsValid ? 0 : 1;
    }
}
