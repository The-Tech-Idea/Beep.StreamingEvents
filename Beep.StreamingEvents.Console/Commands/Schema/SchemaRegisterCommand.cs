using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;

/// <summary>
/// beep-stream schema register &lt;subject&gt; --file &lt;path&gt; [--format json|avro|protobuf|msgpack] [--compatibility mode]
/// Reads a schema definition file and registers it via the admin service.
/// </summary>
internal sealed class SchemaRegisterCommand : AsyncCommand<SchemaRegisterCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<subject>")]
        [Description("Schema subject name (e.g. orders-value).")]
        public string Subject { get; init; } = string.Empty;

        [CommandOption("--file <path>")]
        [Description("Path to the schema definition file (.json, .avsc, .proto).")]
        public string? FilePath { get; init; }

        [CommandOption("--format <format>")]
        [Description("Schema format: JSON, Avro, Protobuf, MessagePack. Auto-detected from extension if omitted.")]
        public string? Format { get; init; }

        [CommandOption("--compatibility <mode>")]
        [Description("Compatibility mode: BACKWARD, FORWARD, FULL, NONE (default: BACKWARD).")]
        public string Compatibility { get; init; } = "BACKWARD";
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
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
        var format = settings.Format ?? DetectFormat(settings.FilePath);

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new SchemaRegisterViewModel
        {
            Subject          = settings.Subject,
            SchemaDefinition = schemaText,
            Format           = format,
            Compatibility    = settings.Compatibility
        };

        var result = await admin.RegisterSchemaAsync(vm, cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Registration failed:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var dto = result.Value!;
        AnsiConsole.MarkupLine(
            $"[bold green]✔ Registered[/]  [white]{Markup.Escape(dto.Subject)}[/] v{dto.Version}  " +
            $"id={Markup.Escape(dto.SchemaId)}  format={dto.Format}");
        return 0;
    }

    private static string DetectFormat(string filePath) =>
        Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".avsc"    => "Avro",
            ".proto"   => "Protobuf",
            ".msgpack" => "MessagePack",
            _          => "JSON"
        };
}
