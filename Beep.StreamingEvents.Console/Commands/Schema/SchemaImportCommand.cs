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
/// beep-stream schema import --file &lt;schemas.zip&gt; [--dry-run]
/// Imports schemas from a ZIP archive created by 'schema export'.
/// </summary>
internal sealed class SchemaImportCommand : AsyncCommand<SchemaImportCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<file>")]
        [Description("Path to the ZIP archive to import (created by 'schema export').")]
        public string FilePath { get; init; } = string.Empty;

        [CommandOption("--dry-run")]
        [Description("Preview what would be imported without registering.")]
        public bool DryRun { get; init; }

        [CommandOption("--skip-errors")]
        [Description("Continue importing remaining schemas if one fails.")]
        public bool SkipErrors { get; init; }
    }

    private sealed record ManifestEntry(
        string Subject, int Version, int SchemaId, string Format, string File);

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

        if (!File.Exists(settings.FilePath))
        {
            AnsiConsole.MarkupLine($"[red]File not found: {Markup.Escape(settings.FilePath)}[/]");
            return 1;
        }

        if (settings.DryRun)
            AnsiConsole.MarkupLine("[yellow]DRY RUN — no schemas will be registered.[/]");

        using var zipStream = new FileStream(settings.FilePath, FileMode.Open, FileAccess.Read);
        using var archive   = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: false);

        // ── Read manifest ─────────────────────────────────────────────────────
        var manifestEntry = archive.GetEntry("manifest.json");
        if (manifestEntry is null)
        {
            AnsiConsole.MarkupLine("[red]Invalid archive: manifest.json not found.[/]");
            return 1;
        }

        List<ManifestEntry> manifestItems;
        try
        {
            using var ms = manifestEntry.Open();
            using var doc = await JsonDocument.ParseAsync(ms, cancellationToken: cancellationToken);

            manifestItems = doc.RootElement
                .GetProperty("entries")
                .EnumerateArray()
                .Select(e => new ManifestEntry(
                    e.GetProperty("subject").GetString()  ?? string.Empty,
                    e.GetProperty("version").GetInt32(),
                    e.GetProperty("schemaId").GetInt32(),
                    e.GetProperty("format").GetString()   ?? "Json",
                    e.GetProperty("file").GetString()     ?? string.Empty))
                .ToList();
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Failed to parse manifest.json: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[grey]Manifest contains {manifestItems.Count} version(s).[/]");

        // ── Import each entry (sorted by subject then version) ────────────────
        int imported = 0;
        int skipped  = 0;
        int failed   = 0;

        foreach (var item in manifestItems.OrderBy(m => m.Subject).ThenBy(m => m.Version))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ze = archive.GetEntry(item.File);
            if (ze is null)
            {
                AnsiConsole.MarkupLine($"[yellow]⚠ Entry file missing in archive: {Markup.Escape(item.File)}[/]");
                skipped++;
                continue;
            }

            string schemaText;
            using (var es = ze.Open())
            using (var sr = new StreamReader(es, System.Text.Encoding.UTF8))
                schemaText = await sr.ReadToEndAsync(cancellationToken);

            if (!Enum.TryParse<StreamSchemaFormat>(item.Format, true, out var format))
                format = StreamSchemaFormat.Json;

            if (settings.DryRun)
            {
                AnsiConsole.MarkupLine(
                    $"[grey]  [DRY] Would register[/] [white]{Markup.Escape(item.Subject)}[/] v{item.Version} ({format})");
                imported++;
                continue;
            }

            try
            {
                var entry = await registry.RegisterSchemaAsync(item.Subject, schemaText, format, cancellationToken);
                catalog.Track(item.Subject, format);
                AnsiConsole.MarkupLine(
                    $"[green]✔[/] Imported [white]{Markup.Escape(entry.Subject)}[/] v{entry.Version} id={entry.SchemaId}");
                imported++;
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine(
                    $"[red]✘[/] Failed to import [white]{Markup.Escape(item.Subject)}[/] v{item.Version}: {Markup.Escape(ex.Message)}");
                failed++;

                if (!settings.SkipErrors)
                {
                    AnsiConsole.MarkupLine("[grey]Use --skip-errors to continue on failure.[/]");
                    return 1;
                }
            }
        }

        AnsiConsole.MarkupLine(
            $"[grey]Done. {imported} imported, {skipped} skipped, {failed} failed.[/]");
        return failed > 0 ? 1 : 0;
    }
}
