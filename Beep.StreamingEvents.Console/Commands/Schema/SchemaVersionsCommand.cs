using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;

/// <summary>
/// beep-stream schema versions &lt;subject&gt; [--short]
/// Lists all registered versions for a schema subject with metadata.
/// </summary>
internal sealed class SchemaVersionsCommand : AsyncCommand<SchemaVersionsCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<subject>")]
        [Description("Schema subject whose versions you want to list.")]
        public string Subject { get; init; } = string.Empty;

        [CommandOption("--short")]
        [Description("Show only version numbers without full metadata.")]
        public bool Short { get; init; }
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

        var versions = await registry.ListVersionsAsync(settings.Subject, cancellationToken);

        if (versions.Count == 0)
        {
            AnsiConsole.MarkupLine($"[yellow]Subject '[white]{Markup.Escape(settings.Subject)}[/]' has no registered versions.[/]");
            return 0;
        }

        if (settings.Short)
        {
            AnsiConsole.MarkupLine($"[white]{Markup.Escape(settings.Subject)}[/]: {string.Join(", ", versions)}");
            return 0;
        }

        var table = new Table()
            .Title($"[cyan]{Markup.Escape(settings.Subject)}[/] — {versions.Count} version(s)")
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Version[/]").Centered())
            .AddColumn(new TableColumn("[bold]Schema ID[/]").Centered())
            .AddColumn(new TableColumn("[bold]Format[/]").Centered())
            .AddColumn(new TableColumn("[bold]Registered At[/]").Centered())
            .AddColumn(new TableColumn("[bold]Size (bytes)[/]").RightAligned());

        await AnsiConsole.Status()
            .StartAsync($"Loading {versions.Count} version(s)…", async ctx =>
            {
                foreach (var v in versions)
                {
                    ctx.Status($"Loading version {v}…");
                    try
                    {
                        var entry = await registry.GetSchemaByVersionAsync(settings.Subject, v, cancellationToken);
                        if (entry is null)
                        {
                            table.AddRow(v.ToString(), "[grey]?[/]", "[grey]?[/]", "[grey]?[/]", "[grey]–[/]");
                            continue;
                        }

                        var fmt  = FormatBadge(entry.Format);
                        var size = System.Text.Encoding.UTF8.GetByteCount(entry.SchemaDefinition);
                        table.AddRow(
                            v.ToString(),
                            entry.SchemaId.ToString(),
                            fmt,
                            entry.RegisteredAt.ToString("yyyy-MM-dd HH:mm:ss"),
                            size.ToString("N0"));
                    }
                    catch
                    {
                        table.AddRow(v.ToString(), "[grey]?[/]", "[grey]?[/]", "[grey]?[/]", "[red]error[/]");
                    }
                }
            });

        AnsiConsole.Write(table);
        return 0;
    }

    private static string FormatBadge(StreamSchemaFormat format) => format switch
    {
        StreamSchemaFormat.Json        => "[bold blue]JSON[/]",
        StreamSchemaFormat.Avro        => "[bold yellow]AVRO[/]",
        StreamSchemaFormat.Protobuf    => "[bold magenta]PROTO[/]",
        StreamSchemaFormat.MessagePack => "[bold orange3]MSGPACK[/]",
        _                              => format.ToString()
    };
}
