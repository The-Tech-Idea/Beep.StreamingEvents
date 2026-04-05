using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Dlq;

/// <summary>
/// beep-stream dlq list [--topic &lt;prefix&gt;]
/// Lists all .dlq topics with their current depth.
/// </summary>
internal sealed class DlqListCommand : AsyncCommand<DlqListCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--topic <prefix>")]
        [Description("Filter output to DLQ topics whose name starts with this prefix.")]
        public string? TopicPrefix { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        // Fetch all topics — use large page size to get a complete list
        var result = await admin.GetTopicsAsync(
            new PaginationRequest { Page = 1, PageSize = 1000 },
            search: null,
            cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var dlqTopics = result.Value!.Items
            .Where(t => t.Name.EndsWith(".dlq", StringComparison.OrdinalIgnoreCase))
            .Where(t => string.IsNullOrEmpty(settings.TopicPrefix)
                     || t.Name.StartsWith(settings.TopicPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.Name)
            .ToList();

        if (dlqTopics.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No .dlq topics found.[/]");
            AnsiConsole.MarkupLine("[grey]DLQ topics are created automatically when messages fail processing.[/]");
            return 0;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]Dead Letter Queues ({dlqTopics.Count})[/]")
            .AddColumn(new TableColumn("[bold]DLQ Topic[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Depth[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Original Topic[/]").LeftAligned());

        foreach (var topic in dlqTopics)
        {
            var originalTopic = topic.Name.EndsWith(".dlq", StringComparison.OrdinalIgnoreCase)
                ? topic.Name[..^4]
                : "—";

            var depthMarkup = topic.MessageCount > 0
                ? $"[red]{topic.MessageCount}[/]"
                : "[grey]0[/]";

            table.AddRow(
                $"[cyan]{Markup.Escape(topic.Name)}[/]",
                depthMarkup,
                Markup.Escape(originalTopic));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"\n[grey]Run [bold]dlq inspect <topic>[/] to browse entries.[/]");
        return 0;
    }
}
