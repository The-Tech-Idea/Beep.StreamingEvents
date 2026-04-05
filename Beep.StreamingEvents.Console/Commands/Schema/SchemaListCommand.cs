using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schema;

/// <summary>
/// beep-stream schema list [--format json|avro|protobuf|msgpack] [--verbose] [--page n] [--page-size n]
/// Lists all registered schema subjects with metadata.
/// </summary>
internal sealed class SchemaListCommand : AsyncCommand<SchemaListCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--format <format>")]
        [Description("Filter by schema format: JSON, Avro, Protobuf, MessagePack.")]
        public string? Format { get; init; }

        [CommandOption("--verbose")]
        [Description("Show compatibility mode per subject.")]
        public bool Verbose { get; init; }

        [CommandOption("--page <n>")]
        [Description("Page number (default: 1).")]
        public int Page { get; init; } = 1;

        [CommandOption("--page-size <n>")]
        [Description("Items per page (default: 50).")]
        public int PageSize { get; init; } = 50;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var result = await admin.GetSchemasAsync(
            new PaginationRequest { Page = settings.Page, PageSize = settings.PageSize },
            cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var paged = result.Value!;
        var items = paged.Items.AsEnumerable();

        // Client-side format filter
        if (!string.IsNullOrWhiteSpace(settings.Format))
            items = items.Where(s => s.Format.Equals(settings.Format, StringComparison.OrdinalIgnoreCase));

        var list = items.OrderBy(s => s.Subject).ToList();

        if (list.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No schemas registered yet. Use 'schema register' to add one.[/]");
            return 0;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold cyan]Subject[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Format[/]").Centered())
            .AddColumn(new TableColumn("[bold]Version[/]").Centered())
            .AddColumn(new TableColumn("[bold]Schema ID[/]").Centered())
            .AddColumn(new TableColumn("[bold]Registered[/]").Centered());

        if (settings.Verbose)
            table.AddColumn(new TableColumn("[bold]Compatibility[/]").Centered());

        foreach (var s in list)
        {
            var fmt = FormatBadge(s.Format);
            var reg = s.RegisteredAt.HasValue ? s.RegisteredAt.Value.ToString("MM-dd HH:mm") : "?";

            if (settings.Verbose)
                table.AddRow(Markup.Escape(s.Subject), fmt, s.Version.ToString(), Markup.Escape(s.SchemaId), reg, Markup.Escape(s.Compatibility));
            else
                table.AddRow(Markup.Escape(s.Subject), fmt, s.Version.ToString(), Markup.Escape(s.SchemaId), reg);
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]{list.Count} subject(s) found.[/]");

        if (paged.TotalPages > 1)
            AnsiConsole.MarkupLine($"[grey]Page {paged.Page}/{paged.TotalPages}  (total: {paged.TotalCount})[/]");

        return 0;
    }

    private static string FormatBadge(string format) => format.ToUpperInvariant() switch
    {
        "JSON"        => "[bold blue]JSON[/]",
        "AVRO"        => "[bold yellow]AVRO[/]",
        "PROTOBUF"    => "[bold magenta]PROTO[/]",
        "MESSAGEPACK" => "[bold orange3]MSGPACK[/]",
        _             => format
    };
}
