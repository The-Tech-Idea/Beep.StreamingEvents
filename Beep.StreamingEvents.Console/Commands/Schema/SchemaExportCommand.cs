using System.ComponentModel;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;

/// <summary>
/// beep-stream schema export --output &lt;file.zip&gt; [--format filter] [--subject filter]
/// Exports all registered schemas (or a filtered subset) to a ZIP archive.
/// Archive layout:
///   manifest.json              — summary of all exported subjects
///   &lt;subject&gt;/v&lt;n&gt;.&lt;ext&gt;      — one file per schema version per subject
/// </summary>
internal sealed class SchemaExportCommand : AsyncCommand<SchemaExportCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--output <path>")]
        [Description("Path for the output ZIP file. Defaults to schemas-&lt;timestamp&gt;.zip.")]
        public string? OutputPath { get; init; }

        [CommandOption("--subject <name>")]
        [Description("Export only this subject. Omit to export all subjects.")]
        public string? Subject { get; init; }

        [CommandOption("--format <format>")]
        [Description("Filter by format: json, avro, protobuf, msgpack.")]
        public string? Format { get; init; }
    }

    private static readonly JsonSerializerOptions _jsonOpts = new() { WriteIndented = true };

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var registry = PlatformHost.Services.GetService<ISchemaRegistry>();
        var catalog  = PlatformHost.Services.GetService<SchemaSubjectCatalog>();

        if (registry == null || catalog == null)
        {
            AnsiConsole.MarkupLine("[red]Schema registry is not available.[/]");
            return 1;
        }

        // ── Resolve subjects ─────────────────────────────────────────────────
        IReadOnlyList<string> subjects;
        if (!string.IsNullOrWhiteSpace(settings.Subject))
        {
            subjects = [settings.Subject];
        }
        else
        {
            subjects = catalog.ListSubjects();
        }

        if (!string.IsNullOrWhiteSpace(settings.Format))
        {
            if (!Enum.TryParse<StreamSchemaFormat>(settings.Format, true, out var filterFmt))
            {
                AnsiConsole.MarkupLine($"[red]Unknown format '{settings.Format}'.[/]");
                return 1;
            }
            subjects = subjects
                .Where(s => catalog.GetFormat(s) == filterFmt)
                .ToList();
        }

        if (subjects.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No subjects matched the filter. Nothing to export.[/]");
            return 0;
        }

        // ── Resolve output path ───────────────────────────────────────────────
        var outputPath = settings.OutputPath
            ?? $"schemas-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.zip";

        // ── Build ZIP ─────────────────────────────────────────────────────────
        var manifestEntries = new List<object>();
        int totalVersions   = 0;

        await AnsiConsole.Progress()
            .StartAsync(async ctx =>
            {
                var task = ctx.AddTask("Exporting", maxValue: subjects.Count);

                using var zipStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
                using var archive   = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: false);

                foreach (var subject in subjects)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var versions = await registry.ListVersionsAsync(subject, cancellationToken).ConfigureAwait(false);
                    var ext      = FormatExtension(catalog.GetFormat(subject));

                    foreach (var v in versions)
                    {
                        var entry = await registry.GetSchemaByVersionAsync(subject, v, cancellationToken).ConfigureAwait(false);
                        if (entry is null) continue;

                        // Safe sub-path: replace : / \ with _
                        var safeName = subject.Replace('/', '_').Replace('\\', '_').Replace(':', '_');
                        var entryPath = $"{safeName}/v{v}{ext}";

                        var ze = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
                        using var zs = ze.Open();
                        using var sw = new StreamWriter(zs, System.Text.Encoding.UTF8);
                        await sw.WriteAsync(entry.SchemaDefinition).ConfigureAwait(false);
                        totalVersions++;

                        manifestEntries.Add(new
                        {
                            subject     = entry.Subject,
                            version     = entry.Version,
                            schemaId    = entry.SchemaId,
                            format      = entry.Format.ToString(),
                            file        = entryPath,
                            registeredAt = entry.RegisteredAt
                        });
                    }

                    task.Increment(1);
                }

                // Write manifest
                var manifestJson = JsonSerializer.Serialize(new
                {
                    exportedAt = DateTimeOffset.UtcNow,
                    subjectCount = subjects.Count,
                    versionCount = totalVersions,
                    entries = manifestEntries
                }, _jsonOpts);

                var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                using var ms = manifestEntry.Open();
                using var mw = new StreamWriter(ms, System.Text.Encoding.UTF8);
                await mw.WriteAsync(manifestJson).ConfigureAwait(false);
            }).ConfigureAwait(false);

        AnsiConsole.MarkupLine(
            $"[bold green]✔ Exported[/] {subjects.Count} subject(s), {totalVersions} version(s) → [white]{Markup.Escape(outputPath)}[/]");
        return 0;
    }

    private static string FormatExtension(StreamSchemaFormat? format) => format switch
    {
        StreamSchemaFormat.Avro        => ".avsc",
        StreamSchemaFormat.Protobuf    => ".proto",
        StreamSchemaFormat.MessagePack => ".json",
        _                              => ".json"
    };
}
